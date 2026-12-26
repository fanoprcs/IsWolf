using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>角色身邊可用的一項操作（顯示在互動提示列，亦對應快捷鍵）。</summary>
public struct InteractionOption
{
    public KeyCode Key;
    public string Label;
    public string Icon;
    public bool Danger;
    public Action Run;

    public InteractionOption(KeyCode key, string label, string icon, Action run, bool danger = false)
    {
        Key = key;
        Label = label;
        Icon = icon;
        Run = run;
        Danger = danger;
    }
}

/// <summary>
/// 房門與山莊大門：
/// - 客房門：房內可讀條上／解鎖、房外可敲門（房內得知確切名字）、狼人領袖每晚全隊共享 1 次破門。
/// - 破門後留下明顯的爪痕門板供白天調查，且後續仍可重新關門與上鎖。
/// - 山莊大門：白天暢通；夜晚自動上鎖，非狼人可直接開鎖營救門外放逐者，狼人僅能消耗破門次數破開。
/// - 由 LodgeMapBuilder 依平面資料建立；互動焦點由 PlayerInteractionController 統一指派。
/// </summary>
public class DoorBehaviors : MonoBehaviour
{
    [Header("門設定")]
    public bool isMainGate;
    public int roomIndex;   // 0..8 對應客房；-1 表山莊大門
    public int doorKey;     // 0..8 客房門、9 大門

    [Header("即時狀態")]
    public bool whetherLock;
    public bool whetherOpen;
    public bool canCheck;
    public int CheckPlayerId = -1;
    public bool successBreakDoor;
    public bool wasBrokenByWolf;

    public string LastBellRingerName { get; private set; }
    /// <summary>門洞範圍（世界座標），互動距離以此範圍最近點計算。</summary>
    public Rect Passage { get; private set; }

    private const float FrameSeconds = 0.045f;

    private GameManager _gm;
    private SpriteRenderer _panel;
    private SpriteRenderer _lamp;
    private SpriteRenderer _dot;
    private BoxCollider2D _collider;
    private AudioSource _audio;
    private Sprite[] _frames;
    private Sprite[] _brokenFrames;
    private LodgeLight _spill;
    private float _frame;
    private float _shake;
    private Vector3 _panelHome;

    public static DoorBehaviors Create(Transform parent, LodgePlan plan, LodgePlan.DoorPx d, int[] themeOrder, LodgeLighting lighting, GameManager gm)
    {
        bool gate = d.gate != 0;
        Vector3 basePos = plan.ToWorld(d.x, d.y);
        GameObject go = new GameObject(gate ? "MainGate" : "Door" + (d.key + 1));
        go.transform.SetParent(parent, false);
        go.transform.position = basePos;

        DoorBehaviors door = go.AddComponent<DoorBehaviors>();
        door._gm = gm;
        door.isMainGate = gate;
        door.roomIndex = gate ? -1 : d.key;
        door.doorKey = d.key;
        door.LastBellRingerName = string.Empty;
        door._frames = WhArt.Frames("doors", gate ? "gate" : "door");
        door._brokenFrames = WhArt.Frames("doors", gate ? "gate_broken" : "door_broken");

        float h = LodgePlan.DoorPassageHeight / WhArt.Ppu;
        float w = (gate ? 72f : 36f) / WhArt.Ppu;
        door.Passage = new Rect(basePos.x - w * 0.5f, basePos.y, w, h);

        int order = CharacterView.SortOrder(basePos.y);
        door._panel = door.NewSprite("Panel", door._frames[0], Vector3.zero, order);
        door._panelHome = door._panel.transform.localPosition;
        if (gate)
        {
            door.NewSprite("Lintel", WhArt.Get("doors", "lintel_gate"), Px(0f, 50f), order + 1);
            door._lamp = door.NewSprite("Lamp", WhArt.Get("doors", "lamp_0"), Px(50.5f, 34f), order - 1);
        }
        else
        {
            door.NewSprite("Lintel", WhArt.Get("doors", "lintel_" + themeOrder[d.key]), Px(0f, 46f), order + 1);
            door.NewSprite("Plaque", WhArt.Get("doors", "plaque_" + (d.key + 1)), Px(0.5f, 65.5f), order + 2);
            door._dot = door.NewSprite("Dot", WhArt.Get("doors", "dot_0"), Px(12.5f, 65.5f), order + 2);
            door._lamp = door.NewSprite("Lamp", WhArt.Get("doors", "lamp_0"), Px(26.5f, 30f), order - 1);
        }

        door._collider = go.AddComponent<BoxCollider2D>();
        door._collider.offset = new Vector2(0f, h * 0.5f);
        door._collider.size = new Vector2(w, h);

        door._audio = go.AddComponent<AudioSource>();
        Sfx.ConfigurePositional(door._audio, 6.2f);

        if (lighting != null)
        {
            // 門開著時，走廊側門口會有一片暖光；純粹反映「門是開的」，不含房內任何資訊
            door._spill = lighting.AddLight(basePos + Px(0f, LodgePlan.DoorPassageHeight + 6f), gate ? 62f : 46f,
                new Color(1f, 0.74f, 0.42f), 0.6f, 0, LodgePlan.ClassPublic, false);
            door._spill.Fade = 0f;
        }
        door.SetDoorStateImmediate(gate, false);
        return door;
    }

    private static Vector3 Px(float x, float y)
    {
        return new Vector3(x / WhArt.Ppu, y / WhArt.Ppu, 0f);
    }

    private SpriteRenderer NewSprite(string childName, Sprite sprite, Vector3 local, int order)
    {
        GameObject go = new GameObject(childName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = local;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = "Object";
        sr.sortingOrder = order;
        return sr;
    }

    // ---------- 狀態套用 ----------

    /// <summary>階段切換時直接同步門的開關與上鎖狀態（不播放開關動畫與音效）。</summary>
    public void SetDoorStateImmediate(bool open, bool locked)
    {
        whetherOpen = open;
        whetherLock = !open && locked;
        if (open) canCheck = false;
        _frame = open ? _frames.Length - 1 : 0f;
        ApplyCollider();
        RefreshVisuals();
    }

    public void ApplyOpenState(bool open)
    {
        bool changed = whetherOpen != open;
        whetherOpen = open;
        if (open)
        {
            whetherLock = false;
            canCheck = false;
        }
        ApplyCollider();
        RefreshVisuals();
        if (changed && SwingAudible) Play(isMainGate ? "gate_open" : open ? "door_open" : "door_close");
    }

    /// <summary>夜裡待在客房時聽不見別扇門的開關聲，其餘情況本來就看得到門在動。門鎖、敲門與破門聲不受此限。</summary>
    private bool SwingAudible
    {
        get
        {
            NightMask mask = _gm != null ? _gm.NightMask : null;
            return mask == null || !mask.RulesActive || mask.ViewerRoom < 0 || mask.ViewerRoom == roomIndex;
        }
    }

    public void ApplyLockState(bool locked)
    {
        if (!whetherOpen)
        {
            whetherLock = locked;
            Play(locked ? "door_lock" : "door_unlock");
        }
        RefreshVisuals();
    }

    public void ApplyBrokenByWolf()
    {
        wasBrokenByWolf = true;
        ApplyOpenState(true);
        Play("door_break");
        _shake = 0.35f;
        WorldFx.Burst(transform.position + Px(0f, 24f), "chip", 9, 2.6f, 0.6f);
        WorldFx.Play("puff", transform.position + Px(0f, 14f), 0.05f, 30);
    }

    /// <summary>重新連線時還原破門痕跡（不播放任何效果）。</summary>
    public void RestoreBrokenMark(bool broken)
    {
        wasBrokenByWolf = broken;
        RefreshVisuals();
    }

    /// <summary>撞門中的回饋：只在破門者本機播放。對其他人而言，破門在成功前不會有任何預警（維持既有規則）。</summary>
    public void ShowBreakHit()
    {
        _shake = 0.22f;
        Play("door_hit");
        WorldFx.Burst(transform.position + Px(0f, 24f), "chip", 3, 1.8f, 0.45f);
    }

    public void OnBellRung(int ringerActorNumber, string ringerName)
    {
        canCheck = true;
        CheckPlayerId = ringerActorNumber;
        LastBellRingerName = ringerName;
        Play("knock");
        _shake = 0.16f;
        WorldFx.Play("knock", transform.position + Px(0f, isMainGate ? 40f : 60f), 0.09f, 60);
    }

    private void ApplyCollider()
    {
        if (_collider == null) return;
        _collider.enabled = !whetherOpen;
        if (whetherOpen) return;

        // 門關上時，若本地玩家正站在門洞裡，推到較近的一側
        PlayerController body = _gm != null ? _gm.GetLocalPlayerController() : null;
        if (body == null || !body.IsAlive) return;
        Vector2 p = body.transform.position;
        Rect r = Passage;
        if (p.x < r.xMin || p.x > r.xMax || p.y < r.yMin - 0.18f || p.y > r.yMax + 0.18f) return;
        bool toNorth = p.y - r.yMin > r.height * 0.5f;
        body.Nudge(new Vector2(p.x, toNorth ? r.yMax + 0.2f : r.yMin - 0.2f));
    }

    private void RefreshVisuals()
    {
        int state = whetherLock ? 1 : wasBrokenByWolf ? 2 : 0;
        if (_lamp != null) _lamp.sprite = WhArt.Get("doors", "lamp_" + state);
        if (_dot != null) _dot.sprite = WhArt.Get("doors", "dot_" + state);
        Sprite[] frames = wasBrokenByWolf ? _brokenFrames : _frames;
        _panel.sprite = frames[Mathf.Clamp(Mathf.RoundToInt(_frame), 0, frames.Length - 1)];
    }

    private void Update()
    {
        float target = whetherOpen ? _frames.Length - 1 : 0f;
        if (_frame != target)
        {
            _frame = Mathf.MoveTowards(_frame, target, Time.deltaTime / FrameSeconds);
            RefreshVisuals();
        }
        if (_spill != null) _spill.Fade = Mathf.MoveTowards(_spill.Fade, whetherOpen ? 1f : 0f, Time.deltaTime / 0.25f);
        if (_shake > 0f)
        {
            _shake -= Time.deltaTime;
            float dx = _shake > 0f ? (Mathf.FloorToInt(Time.time * 32f) % 2 == 0 ? 1f : -1f) / WhArt.Ppu : 0f;
            _panel.transform.localPosition = _panelHome + new Vector3(dx, 0f, 0f);
        }
    }

    private void Play(string sound)
    {
        Sfx.PlayOn(_audio, sound);
    }

    // ---------- 互動 ----------

    public float DistanceTo(Vector2 p)
    {
        Rect r = Passage;
        float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax);
        float dy = Mathf.Max(r.yMin - p.y, 0f, p.y - r.yMax);
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>角色操作門時應面向的位置。</summary>
    private Vector3 HandlePoint
    {
        get { return transform.position + Px(0f, LodgePlan.DoorPassageHeight * 0.5f); }
    }

    private bool IsInsideThisRoom(PlayerController body)
    {
        return body.IsInsideRoom && body.CurrentRoomIndex == roomIndex;
    }

    /// <summary>列出目前可用的操作：只列出「此刻真的能做」的項目，規則一律由 GameRules 判定。</summary>
    public void CollectOptions(PlayerController body, List<InteractionOption> list)
    {
        PlayerSlotData me = _gm != null ? _gm.GetLocalPlayerData() : null;
        if (body == null || me == null || !me.IsAlive) return;

        if (whetherOpen)
        {
            list.Add(new InteractionOption(KeyCode.E, "關門", "door_close", SwitchDoor));
            return;
        }

        bool inside = isMainGate ? !body.IsOutsideLodge : IsInsideThisRoom(body);
        if (!whetherLock) list.Add(new InteractionOption(KeyCode.E, "開門", "door_open", SwitchDoor));

        if (isMainGate)
        {
            bool canOperate = GameRules.CanDirectlyOperateMainGate(me, _gm.CurrentPhase, whetherLock);
            if (canOperate && !whetherLock && _gm.CurrentPhase == GamePhase.night) list.Add(new InteractionOption(KeyCode.R, "上鎖", "lock", LockDoor));
            if (canOperate && whetherLock) list.Add(new InteractionOption(KeyCode.R, "解鎖開門", "unlock", UnlockDoor));
            if (!inside) list.Add(new InteractionOption(KeyCode.T, "拍門求救", "bell", RingTheBell));
            else if (canCheck) list.Add(new InteractionOption(KeyCode.T, "查看門外", "magnifier", CheckPlayer));
        }
        else if (inside)
        {
            if (whetherLock) list.Add(new InteractionOption(KeyCode.R, "解鎖", "unlock", UnlockDoor));
            else list.Add(new InteractionOption(KeyCode.R, "上鎖", "lock", LockDoor));
            if (canCheck) list.Add(new InteractionOption(KeyCode.T, "查看門外", "magnifier", CheckPlayer));
        }
        else
        {
            list.Add(new InteractionOption(KeyCode.T, "敲門", "bell", RingTheBell));
        }

        bool canBreak = GameRules.CanWolfBreakDoor(me, _gm.CurrentPhase, _gm.WolfTeamUsedBreakTonight, whetherOpen, whetherLock);
        if (canBreak && (isMainGate || !inside)) list.Add(new InteractionOption(KeyCode.B, "破門", "door_break", BreakDoor, true));
    }

    public void SwitchDoor()
    {
        if (_gm == null) return;
        PlayerSlotData me = _gm.GetLocalPlayerData();
        PlayerController body = _gm.GetLocalPlayerController();
        if (me == null || !me.IsAlive || body == null) return;
        body.PlayInteract(HandlePoint);

        if (whetherOpen || !whetherLock)
        {
            _gm.CallRpcDoorSwitchStatus(doorKey, !whetherOpen);
            return;
        }

        // 山莊大門夜晚：非狼人可直接解鎖開啟營救門外人；狼人無法直接開門
        if (isMainGate && GameRules.CanDirectlyOperateMainGate(me, _gm.CurrentPhase, whetherLock))
        {
            UnlockDoor();
            return;
        }

        Play("door_locked");
        _shake = 0.2f;
        if (isMainGate)
        {
            GameEventBus.RaiseToast("山莊大門已上鎖！狼人必須由領袖消耗破門能力才能破開大門。", UiTheme.Danger);
            return;
        }
        const string msg = "房門已上鎖（須由房內解鎖，或由狼人領袖破門）。";
        GameEventBus.RaiseToast(msg, UiTheme.Ice);
        _gm.AppendSystemNotebookLog(msg);
    }

    /// <summary>上／解鎖共同前置檢查：客房門僅能從房內操作。</summary>
    private bool TryReachLock(string action)
    {
        PlayerController body = _gm.GetLocalPlayerController();
        if (body == null || !body.IsAlive) return false;
        if (!isMainGate && !IsInsideThisRoom(body))
        {
            GameEventBus.RaiseToast("客房門僅能從房間內部" + action + "！", UiTheme.Amber);
            return false;
        }
        body.PlayInteract(HandlePoint);
        return true;
    }

    public void LockDoor()
    {
        if (_gm == null || whetherOpen || whetherLock || !TryReachLock("上鎖")) return;
        _gm.StartProgress("上鎖中", "lock", GameConfig.LockDoorDuration, false, doorKey, () =>
        {
            if (whetherOpen) return;
            _gm.CallRpcDoorSwitchLock(doorKey, true);
            GameEventBus.RaiseToast(isMainGate ? "已將山莊大門上鎖。" : "已將房門上鎖。", UiTheme.Good);
        });
    }

    public void UnlockDoor()
    {
        if (_gm == null || whetherOpen || !whetherLock || !TryReachLock("解鎖")) return;
        _gm.StartProgress("解鎖中", "unlock", GameConfig.UnlockDoorDuration, false, doorKey, () =>
        {
            if (whetherOpen) return;
            _gm.CallRpcDoorSwitchLock(doorKey, false);
            if (isMainGate) _gm.CallRpcDoorSwitchStatus(doorKey, true);
            GameEventBus.RaiseToast(isMainGate ? "已解鎖並開啟山莊大門！" : "已將房門解鎖。", UiTheme.Good);
        });
    }

    public void RingTheBell()
    {
        if (_gm == null) return;
        PlayerController body = _gm.GetLocalPlayerController();
        if (body != null) body.PlayInteract(HandlePoint);
        _gm.CallRpcRingTheBell(doorKey, _gm.LocalActorNumber);
        GameEventBus.RaiseToast(isMainGate ? "你用力拍打了山莊大門！" : "已敲門通知房內的人。", UiTheme.Paper);
    }

    public void CheckPlayer()
    {
        if (_gm == null || !canCheck) return;
        canCheck = false;
        string ringer = string.IsNullOrEmpty(LastBellRingerName) ? ("玩家#" + CheckPlayerId) : LastBellRingerName;
        string info = "門外敲門的人是：【" + ringer + "】";
        GameEventBus.RaiseToast(info, UiTheme.Ice);
        _gm.AppendSystemNotebookLog(info);
    }

    public void BreakDoor()
    {
        if (_gm == null) return;
        PlayerSlotData me = _gm.GetLocalPlayerData();
        PlayerController body = _gm.GetLocalPlayerController();
        if (body == null || !GameRules.CanWolfBreakDoor(me, _gm.CurrentPhase, _gm.WolfTeamUsedBreakTonight, whetherOpen, whetherLock))
        {
            GameEventBus.RaiseToast("目前無法破門（僅狼人領袖每晚可破門一次）。", UiTheme.Danger);
            return;
        }

        successBreakDoor = true;
        body.PlayInteract(HandlePoint);
        _gm.StartProgress("破門中", "door_break", GameConfig.WolfBreakDoorDuration, true, doorKey, () =>
        {
            if (!successBreakDoor || _gm.WolfTeamUsedBreakTonight || _gm.CurrentPhase != GamePhase.night) return;
            _gm.CallRpcWolfBreakDoor(doorKey);
            GameEventBus.RaiseToast("破門成功！門鎖已損壞。", UiTheme.Danger);
        });
    }
}
