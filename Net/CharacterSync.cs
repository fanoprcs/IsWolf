using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// 角色位置與姿態同步（取代 PhotonTransformView）：
/// - 擁有者以 10 Hz、僅在數值改變時送出「位置 + 朝向 + 姿態 + 傳送序號」，每次 8 bytes 左右。
/// - 其他客戶端依「播放時鐘」等速內插。時鐘落後的幅度由封包實際到達的間隔決定：網路好時約 0.2 秒，
///   網路差時自動拉長；有落差時只微調播放速度，不會停一下再衝一下。
/// - 停下再起步時補上停留點，不會出現慢速滑行；傳送序號改變時直接定位，不會看到角色橫越整張地圖滑過去。
/// </summary>
public class CharacterSync : MonoBehaviour, IPunObservable
{
    private const float Quant = 256f;
    /// <summary>延遲之外再預留約一格畫面的時間。</summary>
    private const double DelayMargin = 0.012;
    private const double MaxDelay = 0.5;
    /// <summary>移動途中的空檔在此之內視為掉包，直接內插過去；更久則視為停留後重新起步。</summary>
    private const double LossGap = 0.6;
    /// <summary>播放時鐘誤差超過此值（剛開始、長時間卡頓）時直接校正。</summary>
    private const double ClockSnap = 0.6;

    private struct State
    {
        public double Time;
        public Vector2 Position;
        public Facing Facing;
        public CharacterPose Pose;
        /// <summary>與前一筆位置相同：擁有者已停下，之後不會再送封包。</summary>
        public bool Resting;
    }

    private readonly List<State> _buffer = new List<State>(24);
    private byte _teleportSeq;
    private byte _lastSeq;
    private bool _received;
    private float _holdUntil;
    private float _interval = 0.1f;
    private double _delay = 0.15;
    private double _clock;

    // 由擁有者的控制器每幀填入
    public Facing SendFacing;
    public CharacterPose SendPose;

    /// <summary>最近一次內插得到的朝向與姿態（遠端使用）。</summary>
    public Facing RemoteFacing { get; private set; }
    public CharacterPose RemotePose { get; private set; }
    public bool HasRemoteState { get { return _received; } }

    private void Awake()
    {
        _interval = 1f / Mathf.Max(1, PhotonNetwork.SerializationRate);
        _delay = System.Math.Min(MaxDelay, _interval + 0.02 + PhotonNetwork.GetPing() * 0.001);
    }

    /// <summary>擁有者傳送後呼叫。</summary>
    public void MarkTeleport()
    {
        unchecked { _teleportSeq++; }
    }

    /// <summary>
    /// 所有客戶端都已知道角色應該出現的位置（例如入夜傳送回房）時，先行定位並暫時忽略較舊的封包。
    /// </summary>
    public void ForceRemotePosition(float ignoreSeconds)
    {
        _buffer.Clear();
        _holdUntil = Time.unscaledTime + ignoreSeconds;
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            Vector2 p = transform.position;
            int x = Mathf.Clamp(Mathf.RoundToInt(p.x * Quant), short.MinValue, short.MaxValue);
            int y = Mathf.Clamp(Mathf.RoundToInt(p.y * Quant), short.MinValue, short.MaxValue);
            stream.SendNext((x << 16) | (y & 0xFFFF));
            stream.SendNext((short)((int)SendFacing | ((int)SendPose << 2) | (_teleportSeq << 8)));
            return;
        }

        int packed = (int)stream.ReceiveNext();
        int flags = (short)stream.ReceiveNext() & 0xFFFF;
        State s;
        s.Position = new Vector2((short)(packed >> 16) / Quant, (short)(packed & 0xFFFF) / Quant);
        s.Facing = (Facing)(flags & 3);
        s.Pose = (CharacterPose)((flags >> 2) & 15);
        s.Time = info.SentServerTime;
        s.Resting = true;
        byte seq = (byte)(flags >> 8);

        bool jump = !_received || seq != _lastSeq;
        if (!jump && Time.unscaledTime < _holdUntil) return;
        _received = true;
        _lastSeq = seq;
        if (jump)
        {
            _holdUntil = 0f;
            _buffer.Clear();
            _buffer.Add(s);
            Apply(s.Position);
            RemoteFacing = s.Facing;
            RemotePose = s.Pose;
            CharacterView view = GetComponent<CharacterView>();
            if (view != null) view.ResetMotion();
            return;
        }

        if (_buffer.Count > 0)
        {
            State last = _buffer[_buffer.Count - 1];
            if (s.Time <= last.Time) return;
            double gap = s.Time - last.Time;
            // 靜止時不會送封包；重新起步前補一個「仍停在原地」的狀態，內插才會從正確時間開始
            if (gap > _interval * 2.2 && (last.Resting || gap > LossGap))
            {
                last.Time = s.Time - _interval;
                _buffer.Add(last);
            }
            s.Resting = s.Position == last.Position;
            // 前一筆資料要撐到這一筆到達為止，所需時間就是內插該有的延遲：不夠時很快拉長，網路變好後慢慢縮短
            double from = last.Resting ? System.Math.Max(last.Time, s.Time - _interval) : last.Time;
            double need = System.Math.Min(MaxDelay, PhotonNetwork.Time - from);
            _delay += (need - _delay) * (need > _delay ? 0.5 : 0.03);
        }
        _buffer.Add(s);
        if (_buffer.Count > 20) _buffer.RemoveAt(0);
    }

    private void Apply(Vector2 p)
    {
        transform.position = new Vector3(p.x, p.y, 0f);
    }

    /// <summary>播放時鐘平時等速前進，有落差時只微調速度；移動途中缺封包就停在最後一筆，資料到了再慢慢追上。</summary>
    private void AdvanceClock()
    {
        double target = PhotonNetwork.Time - _delay - DelayMargin;
        double error = target - _clock;
        if (System.Math.Abs(error) > ClockSnap) _clock = target;
        else _clock += Time.unscaledDeltaTime * (1f + Mathf.Clamp((float)error * 2.5f, -0.15f, 0.25f));
        State newest = _buffer[_buffer.Count - 1];
        if (!newest.Resting && _clock > newest.Time) _clock = newest.Time;
    }

    /// <summary>遠端角色每幀呼叫：依緩衝內插位置。</summary>
    public void TickRemote()
    {
        if (!_received || _buffer.Count == 0) return;
        AdvanceClock();
        double t = _clock;
        while (_buffer.Count >= 2 && _buffer[1].Time <= t) _buffer.RemoveAt(0);

        State a = _buffer[0];
        if (_buffer.Count == 1 || t <= a.Time)
        {
            if (t >= a.Time || _buffer.Count == 1) MoveTowards(a.Position);
            RemoteFacing = a.Facing;
            RemotePose = a.Pose;
            return;
        }
        State b = _buffer[1];
        float k = Mathf.Clamp01((float)((t - a.Time) / System.Math.Max(0.0001, b.Time - a.Time)));
        MoveTowards(Vector2.Lerp(a.Position, b.Position, k));
        RemoteFacing = b.Facing;
        RemotePose = b.Pose;
    }

    /// <summary>小誤差用高速收斂吸收，避免封包抖動造成瞬間位移。</summary>
    private void MoveTowards(Vector2 target)
    {
        Vector2 cur = transform.position;
        float dist = Vector2.Distance(cur, target);
        float maxStep = Mathf.Max(GameConfig.GhostMoveSpeed * 2.2f, dist * 12f) * Time.deltaTime;
        Apply(dist <= maxStep ? target : Vector2.MoveTowards(cur, target, maxStep));
    }
}
