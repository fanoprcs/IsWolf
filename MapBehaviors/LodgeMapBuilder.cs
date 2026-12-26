using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 咆哮山莊「箱庭式隨機地圖」建置器：
/// - 三套佈局（ClassicManor / TwinCorridors / GrandLoop）各有一張預先繪製的整圖與對應的平面資料（LodgePlan）；
///   9 種客房裝潢依 mapSeed 在所有客戶端以相同順序洗牌，結果完全確定性。
/// - 牆、門、家具、燈光、碰撞都讀同一份平面資料，畫面與碰撞邊界一致。
/// - 以協程分段建置，載入畫面可持續播放並回報真實進度。
/// </summary>
public class LodgeMapBuilder : MonoBehaviour
{
    public DoorBehaviors[] AllDoors { get; private set; }
    public ComputerBehavior[] AllComputers { get; private set; }
    public DoorBehaviors MainGateDoor { get; private set; }
    public LodgePlan Plan { get; private set; }
    public LodgeScenery Scenery { get; private set; }
    public bool IsBuilt { get; private set; }
    /// <summary>會議桌中央（討論時大家面向的位置）。</summary>
    public Vector3 TablePosition { get; private set; }
    /// <summary>壁爐等火源位置（供環境音與火星粒子使用）。</summary>
    public readonly List<Vector3> FirePoints = new List<Vector3>();

    private readonly Vector3[] _roomSpawnPositions = new Vector3[GameConfig.MaxRooms];
    private readonly Vector3[] _lobbySeatPositions = new Vector3[GameConfig.MaxPlayers];
    private readonly List<LodgeLight> _moonCones = new List<LodgeLight>();
    private Vector3 _outdoorExilePos;
    private GameObject _root;

    public Vector3 GetRoomSpawnPosition(int roomIndex)
    {
        if (roomIndex >= 0 && roomIndex < _roomSpawnPositions.Length) return _roomSpawnPositions[roomIndex];
        return _lobbySeatPositions[0];
    }

    public Vector3 GetLobbySeatPosition(int slotIndex)
    {
        if (slotIndex >= 0 && slotIndex < _lobbySeatPositions.Length) return _lobbySeatPositions[slotIndex];
        return Vector3.zero;
    }

    public Vector3 GetOutdoorExilePosition()
    {
        return _outdoorExilePos;
    }

    public IEnumerator BuildLodge(int mapSeed, MapLayoutMode layoutMode, GameManager gm, Action<float> progress)
    {
        IsBuilt = false;
        FirePoints.Clear();
        _moonCones.Clear();
        if (_root != null) Destroy(_root);
        _root = new GameObject("Lodge_" + layoutMode);
        _root.transform.SetParent(transform, false);
        Scenery = _root.AddComponent<LodgeScenery>();

        // 1. 平面資料與底圖
        Plan = LodgePlan.Load(layoutMode);
        ResourceRequest req = Resources.LoadAsync<Sprite>("WH/Maps/map_" + LodgePlan.FileName(layoutMode));
        while (!req.isDone)
        {
            Report(progress, 0.05f + req.progress * 0.35f);
            yield return null;
        }
        CreateSprite(_root.transform, "Ground", (Sprite)req.asset, Plan.ToWorld(Plan.WidthPx * 0.5f, Plan.HeightPx * 0.5f), 0);
        Report(progress, 0.42f);
        yield return null;

        LodgeLighting lighting = LodgeLighting.Instance;
        if (lighting != null) lighting.Configure(Plan);
        BuildSolids();
        for (int i = 0; i < Plan.seats.Length && i < _lobbySeatPositions.Length; i++)
        {
            _lobbySeatPositions[i] = Plan.ToWorld(Plan.seats[i].x, Plan.seats[i].y);
        }
        _outdoorExilePos = Plan.ToWorld(Plan.exile.x, Plan.exile.y);
        TablePosition = Plan.ToWorld(Plan.table.x, Plan.table.y);
        Report(progress, 0.5f);
        yield return null;

        // 2. 公區與戶外道具
        Transform props = NewGroup("Props");
        foreach (LodgePlan.Prop p in Plan.props) PlaceProp(props, p, 0f, 0f, false);
        foreach (LodgePlan.Prop p in Plan.walls) PlaceProp(props, p, 0f, 0f, true);
        foreach (LodgePlan.PointPx seat in Plan.seats)
        {
            SpriteRenderer stool = Scenery.Add(props, "stool", Plan.ToWorld(seat.x, seat.y + 3f), false, false);
            if (stool != null) stool.sortingOrder -= 4;
        }
        foreach (LodgePlan.LightPx l in Plan.lights) PlaceLight(lighting, l, 0f, 0f, 0);
        Report(progress, 0.66f);
        yield return null;

        // 3. 九間客房：依種子洗牌裝潢主題
        LodgeThemes themes = WhArt.Data<LodgeThemes>("Maps/themes");
        int[] themeOrder = GameRules.ShuffleRoomThemes(mapSeed);
        AllComputers = new ComputerBehavior[GameConfig.MaxRooms];
        AllDoors = new DoorBehaviors[GameConfig.MaxRooms + 1];
        for (int r = 0; r < GameConfig.MaxRooms; r++)
        {
            BuildRoom(r, themes.items[themeOrder[r] % themes.items.Length], lighting, gm);
            if (r % 3 != 2) continue;
            Report(progress, 0.66f + 0.24f * (r + 1) / GameConfig.MaxRooms);
            yield return null;
        }

        // 4. 房門與山莊大門
        Transform doors = NewGroup("Doors");
        foreach (LodgePlan.DoorPx d in Plan.doors)
        {
            DoorBehaviors door = DoorBehaviors.Create(doors, Plan, d, themeOrder, lighting, gm);
            AllDoors[d.gate != 0 ? GameConfig.MaxRooms : d.key] = door;
            if (d.gate != 0) MainGateDoor = door;
        }
        Physics2D.SyncTransforms();

        CameraFollow2D cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow2D>() : null;
        if (cam != null)
        {
            Vector3 topLeft = Plan.ToWorld(0f, 0f);
            Vector3 bottomRight = Plan.ToWorld(Plan.WidthPx, Plan.HeightPx);
            cam.SetBounds(Rect.MinMaxRect(topLeft.x, bottomRight.y, bottomRight.x, topLeft.y));
        }
        IsBuilt = true;
        Report(progress, 1f);
        yield return null;
    }

    private static void Report(Action<float> progress, float value)
    {
        if (progress != null) progress(value);
    }

    private Transform NewGroup(string groupName)
    {
        GameObject go = new GameObject(groupName);
        go.transform.SetParent(_root.transform, false);
        return go.transform;
    }

    private static void CreateSprite(Transform parent, string name, Sprite sprite, Vector3 pos, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = "Ground";
        sr.sortingOrder = order;
    }

    /// <summary>牆體碰撞：合併成連續輪廓，角色貼牆滑行不會卡在接縫。</summary>
    private void BuildSolids()
    {
        GameObject go = new GameObject("Solids");
        go.transform.SetParent(_root.transform, false);
        Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Static;
        CompositeCollider2D composite = go.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Outlines;
        composite.generationType = CompositeCollider2D.GenerationType.Manual;
        foreach (LodgePlan.RectPx s in Plan.solids) AddBox(go, s.x, s.y, s.w, s.h);

        // 門洞兩側門柱：畫面上的門框比 36 px（大門 72 px）的格寬各窄 5 px
        foreach (LodgePlan.DoorPx d in Plan.doors)
        {
            float half = d.gate != 0 ? 36f : 18f;
            const float post = 5f;
            const float h = LodgePlan.DoorPassageHeight;
            AddBox(go, d.x - half, d.y - h, post, h);
            AddBox(go, d.x + half - post, d.y - h, post, h);
        }
        composite.GenerateGeometry();
    }

    private void AddBox(GameObject go, float x, float y, float w, float h)
    {
        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.usedByComposite = true;
        box.offset = Plan.ToWorld(x + w * 0.5f, y + h * 0.5f);
        box.size = new Vector2(w, h) / WhArt.Ppu;
    }

    private void PlaceProp(Transform parent, LodgePlan.Prop p, float dx, float dy, bool wall)
    {
        Vector3 pos = Plan.ToWorld(p.x + dx, p.y + dy);
        SpriteRenderer sr = Scenery.Add(parent, p.n, pos, p.f != 0, wall);
        if (sr == null) return;
        if (!wall && p.cw > 0f && p.cd > 0f)
        {
            BoxCollider2D box = sr.gameObject.AddComponent<BoxCollider2D>();
            box.offset = new Vector2(0f, p.cd * 0.5f) / WhArt.Ppu;
            box.size = new Vector2(p.cw, p.cd) / WhArt.Ppu;
        }
        if (p.n == "fireplace" || p.n == "stove") FirePoints.Add(pos + new Vector3(0f, 12f / WhArt.Ppu, 0f));
    }

    private void PlaceLight(LodgeLighting lighting, LodgePlan.LightPx l, float dx, float dy, byte forcedClass)
    {
        if (lighting == null) return;
        Vector3 pos = Plan.ToWorld(l.x + dx, l.y + dy);
        byte cls = forcedClass != 0 ? forcedClass : Plan.ClassAt(pos);
        if (cls == LodgePlan.ClassNone) cls = Plan.ClassAt(Plan.ToWorld(l.x + dx, l.y + dy + 30f));
        Color c;
        ColorUtility.TryParseHtmlString("#" + l.c, out c);
        LodgeLight light = lighting.AddLight(pos, l.r, c, l.i, l.fl, cls, l.k == "cone");
        if (light.Cone) _moonCones.Add(light);
    }

    private void BuildRoom(int roomIndex, LodgeThemes.Theme theme, LodgeLighting lighting, GameManager gm)
    {
        LodgePlan.PointPx slot = Plan.slots[roomIndex];
        Transform group = NewGroup("Room" + (roomIndex + 1) + "_" + theme.id);
        CreateSprite(group, "Interior", WhArt.Get("rooms", "room_" + theme.index), Plan.ToWorld(slot.x, slot.y - LodgePlan.WallFaceHeight), 1);

        foreach (LodgePlan.Prop p in theme.props) PlaceProp(group, p, slot.x, slot.y, false);
        foreach (LodgePlan.Prop p in theme.walls) PlaceProp(group, p, slot.x, slot.y, true);
        foreach (LodgePlan.LightPx l in theme.lights) PlaceLight(lighting, l, slot.x, slot.y, (byte)(roomIndex + 1));

        AllComputers[roomIndex] = ComputerBehavior.Create(group, Plan.ToWorld(slot.x + theme.pcx, slot.y + theme.pcy), roomIndex, lighting, gm);
        _roomSpawnPositions[roomIndex] = Plan.ToWorld(slot.x + theme.sx, slot.y + theme.sy);
    }

    /// <summary>日夜切換：窗景與窗外光。</summary>
    public void SetNight(bool night)
    {
        if (Scenery != null) Scenery.SetNightWindows(night);
        foreach (LodgeLight cone in _moonCones)
        {
            cone.Color = night ? new Color(0.50f, 0.62f, 0.91f) : new Color(1f, 0.93f, 0.78f);
            cone.Intensity = night ? 0.55f : 1.15f;
        }
    }
}
