using System.Collections.Generic;
using UnityEngine;

/// <summary>一組互動提示（同一個物件的所有可用操作）。</summary>
public sealed class InteractionGroup
{
    public string Title;
    public string Note;
    public Color NoteColor;
    /// <summary>提示框靠右擺放時的左緣（世界座標，物件右側中央）。</summary>
    public Vector3 Anchor;
    /// <summary>右側放不下時改靠左擺放的右緣。</summary>
    public Vector3 AnchorLeft;
    /// <summary>提示框上緣不可高過此處（房門上方寫著住客名字）。</summary>
    public Vector3? Ceiling;
    public readonly List<InteractionOption> Options = new List<InteractionOption>();
    public bool Active;

    public void Begin(string title, string note, Color noteColor, Vector3 center, float halfWidth)
    {
        Title = title;
        Note = note;
        NoteColor = noteColor;
        Anchor = center + new Vector3(halfWidth, 0f, 0f);
        AnchorLeft = center - new Vector3(halfWidth, 0f, 0f);
        Options.Clear();
        Active = true;
    }
}

/// <summary>
/// 集中式互動偵測：每幀找出離本地存活玩家最近的門、電腦與屍體，
/// 只列出「距離、身分、階段都符合」的操作交給 HUD 顯示，並統一處理快捷鍵（E/R/T/B/C/F/空白）。
/// </summary>
public class PlayerInteractionController : MonoBehaviour
{
    public DoorBehaviors ActiveDoor { get; private set; }
    public ComputerBehavior ActiveComputer { get; private set; }
    public readonly InteractionGroup DoorGroup = new InteractionGroup();
    public readonly InteractionGroup ComputerGroup = new InteractionGroup();
    public readonly InteractionGroup CorpseGroup = new InteractionGroup();

    private GameManager _gm;
    private CorpseDragController _drag;

    private void Update()
    {
        if (_gm == null) _gm = GameManager.Instance;
        DoorGroup.Active = ComputerGroup.Active = CorpseGroup.Active = false;
        if (_gm == null || !_gm.gameStart) return;

        PlayerController me = _gm.GetLocalPlayerController();
        bool canInteract = me != null && me.IsAlive && !_gm.PhaseChanging && (_gm.CurrentPhase == GamePhase.day || _gm.CurrentPhase == GamePhase.night);
        if (!canInteract)
        {
            ActiveDoor = null;
            SetComputer(null);
            return;
        }

        Vector2 pos = me.transform.position;
        ActiveDoor = NearestDoor(pos);
        SetComputer(NearestComputer(pos));

        if (ActiveDoor != null)
        {
            DoorBehaviors d = ActiveDoor;
            string state = d.whetherOpen ? "開啟" : d.whetherLock ? "已上鎖" : "未上鎖";
            Color tint = d.whetherLock ? UiTheme.Amber : UiTheme.PaperDim;
            if (d.wasBrokenByWolf)
            {
                state = d.whetherOpen ? "門板有爪痕" : state + "・有爪痕";
                tint = UiTheme.Danger;
            }
            Vector3 center = new Vector3(d.Passage.center.x, d.Passage.yMin + 1.3f, 0f);
            DoorGroup.Begin(d.isMainGate ? "山莊大門" : d.roomIndex + 1 + " 號客房", state, tint, center, d.Passage.width * 0.5f + 0.4f);
            DoorGroup.Ceiling = d.isMainGate ? (Vector3?)null : d.transform.position + DoorLabels.SignEdge;
            d.CollectOptions(me, DoorGroup.Options);
        }

        if (ActiveComputer != null)
        {
            ComputerGroup.Begin("客房電腦", ActiveComputer.StatusLabel, ActiveComputer.HasNewMessage ? UiTheme.Teal : UiTheme.PaperDim,
                ActiveComputer.transform.position + new Vector3(0f, 0.85f, 0f), 0.95f);
            ActiveComputer.CollectOptions(ComputerGroup.Options);
        }

        CollectCorpse(me);

        if (!me.CanMoveNow) return;
        RunHotkeys(DoorGroup);
        RunHotkeys(ComputerGroup);
        RunHotkeys(CorpseGroup);
        // 門鎖著時按 E 仍會嘗試轉動門把（給予上鎖回饋）
        if (ActiveDoor != null && !ActiveDoor.whetherOpen && ActiveDoor.whetherLock && GameInput.KeyDown(KeyCode.E)) ActiveDoor.SwitchDoor();
    }

    private void CollectCorpse(PlayerController me)
    {
        if (_drag == null) _drag = GetComponent<CorpseDragController>();
        if (_drag == null) return;
        PlayerController corpse = _drag.NearestCorpse;
        if (corpse == null) return;
        bool named = corpse.Visibility == EntityVisibility.Visible;
        CorpseGroup.Begin(named ? corpse.DisplayName : "屍體", _drag.IsLocalDragging ? "搬運中・移動變慢" : named ? "已死亡" : string.Empty,
            UiTheme.Danger, corpse.transform.position + new Vector3(0f, 0.4f, 0f), 0.95f);
        CorpseGroup.Options.Add(new InteractionOption(KeyCode.F, _drag.IsLocalDragging ? "放下" : "搬運屍體", "drag", _drag.ToggleDrag));
    }

    private static void RunHotkeys(InteractionGroup group)
    {
        if (!group.Active) return;
        for (int i = 0; i < group.Options.Count; i++)
        {
            if (!GameInput.KeyDown(group.Options[i].Key)) continue;
            group.Options[i].Run();
            return;
        }
    }

    private DoorBehaviors NearestDoor(Vector2 pos)
    {
        DoorBehaviors best = null;
        float bestDist = GameConfig.DoorInteractRadius;
        DoorBehaviors[] doors = _gm.GetAllDoors();
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null) continue;
            float d = doors[i].DistanceTo(pos);
            if (d > bestDist) continue;
            bestDist = d;
            best = doors[i];
        }
        return best;
    }

    private ComputerBehavior NearestComputer(Vector2 pos)
    {
        ComputerBehavior best = null;
        float bestDist = GameConfig.ComputerInteractRadius;
        ComputerBehavior[] pcs = _gm.GetAllComputers();
        for (int i = 0; i < pcs.Length; i++)
        {
            if (pcs[i] == null) continue;
            float d = Vector2.Distance(pos, pcs[i].UsePoint);
            if (d > bestDist) continue;
            bestDist = d;
            best = pcs[i];
        }
        return best;
    }

    /// <summary>結束所有進行中的互動（死亡、對局結束）。</summary>
    public void CloseAll()
    {
        SetComputer(null);
        ActiveDoor = null;
        DoorGroup.Active = ComputerGroup.Active = CorpseGroup.Active = false;
    }

    private void SetComputer(ComputerBehavior next)
    {
        if (ActiveComputer != null && ActiveComputer != next) ActiveComputer.OnFocusLost();
        ActiveComputer = next;
    }
}
