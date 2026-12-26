using System;
using UnityEngine;

/// <summary>山莊區域種類（決定腳步聲、光照分類與區域名稱）。</summary>
public enum LodgeZone
{
    Wall,
    Outdoors,
    Corridor,
    Lobby,
    Living,
    Kitchen,
    Bath,
    GuestRoom
}

/// <summary>
/// 山莊平面資料（Resources/WH/Maps/plan_*.json），由 tools/art/world.mjs 與地圖底圖一起輸出，
/// 所以牆面、碰撞、門位、燈光與畫面永遠一致。座標單位為美術像素、原點左上；本類別負責換算成世界座標。
/// </summary>
[Serializable]
public class LodgePlan
{
    [Serializable] public class RectPx { public float x, y, w, h; }
    [Serializable] public class PointPx { public float x, y; }
    [Serializable] public class DoorPx { public int key; public float x, y; public int gate; }
    [Serializable] public class Prop { public string n; public float x, y; public int f; public float cw, cd; }
    [Serializable] public class LightPx { public string k; public float x, y, r; public string c; public float i; public int fl; }

    public string name;
    public int cell, cols, rows;
    public float ox, oy;
    public string cells;
    public RectPx[] solids;
    public PointPx[] slots;
    public DoorPx[] doors;
    public PointPx[] seats;
    public PointPx table;
    public PointPx exile;
    public Prop[] props;
    public Prop[] walls;
    public LightPx[] lights;

    public const float DoorPassageHeight = 72f;
    public const float WallFaceHeight = 60f;

    public const byte ClassNone = 0;
    public const byte ClassPublic = 10;
    public const byte ClassOutdoors = 11;
    public const byte ClassDoorway = 12;
    public const int ClassCount = 13;

    /// <summary>每格的空間歸屬（誰在哪裡）：0 牆頂、1..9 客房（含門洞）、10 公區、11 室外。</summary>
    [NonSerialized] public byte[] Classes;
    /// <summary>每格的光照分類：與歸屬相同，但門楣屬於走廊、門洞另成一類，門板與房號永遠看得見。</summary>
    [NonSerialized] public byte[] LightClasses;

    public float WidthPx { get { return cols * cell; } }
    public float HeightPx { get { return rows * cell; } }

    public static LodgePlan Load(MapLayoutMode layout)
    {
        LodgePlan plan = WhArt.Data<LodgePlan>("Maps/plan_" + FileName(layout));
        plan.BuildClasses();
        return plan;
    }

    public static string FileName(MapLayoutMode layout)
    {
        switch (layout)
        {
            case MapLayoutMode.TwinCorridors: return "twin";
            case MapLayoutMode.GrandLoop: return "loop";
            default: return "classic";
        }
    }

    private void BuildClasses()
    {
        Classes = new byte[cols * rows];
        LightClasses = new byte[cols * rows];
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                char ch = cells[r * cols + c];
                byte k;
                byte light = 0;
                if (ch == '#') k = ClassNone;
                else if (ch == '.' || ch == 'Y') k = ClassOutdoors;
                else if (ch >= '0' && ch <= '8') k = (byte)(ch - '0' + 1);
                else if (ch == 'D')
                {
                    float px = (c + 0.5f) * cell, py = (r + 0.5f) * cell;
                    DoorPx d = DoorAt(px, py);
                    k = d != null ? (byte)(d.key + 1) : ClassPublic;
                    light = d != null && py > d.y - DoorPassageHeight + 24f ? ClassDoorway : ClassPublic;
                }
                else k = ClassPublic;
                Classes[r * cols + c] = k;
                LightClasses[r * cols + c] = light != 0 ? light : k;
            }
        }
    }

    private DoorPx DoorAt(float px, float py)
    {
        for (int i = 0; i < doors.Length; i++)
        {
            DoorPx d = doors[i];
            if (d.gate == 0 && Mathf.Abs(px - d.x) <= 24f && py <= d.y + 1f && py >= d.y - DoorPassageHeight - 1f) return d;
        }
        return null;
    }

    public Vector3 ToWorld(float px, float py)
    {
        return new Vector3((px - ox) / WhArt.Ppu, (oy - py) / WhArt.Ppu, 0f);
    }

    /// <summary>世界座標 -> 地圖像素（左下原點，供光照貼圖使用）。</summary>
    public Vector2 ToMapPx(Vector2 world)
    {
        return new Vector2(world.x * WhArt.Ppu + ox, HeightPx - oy + world.y * WhArt.Ppu);
    }

    private int CellIndex(Vector2 world)
    {
        int c = Mathf.FloorToInt((world.x * WhArt.Ppu + ox) / cell);
        int r = Mathf.FloorToInt((oy - world.y * WhArt.Ppu) / cell);
        if (c < 0 || r < 0 || c >= cols || r >= rows) return -1;
        return r * cols + c;
    }

    public byte ClassAt(Vector2 world)
    {
        int i = CellIndex(world);
        return i < 0 ? ClassOutdoors : Classes[i];
    }

    /// <summary>所在客房索引（含門洞）；不在客房內回傳 -1。</summary>
    public int RoomAt(Vector2 world)
    {
        byte k = ClassAt(world);
        return k >= 1 && k <= GameConfig.MaxRooms ? k - 1 : -1;
    }

    public bool IsOutdoors(Vector2 world)
    {
        return ClassAt(world) == ClassOutdoors;
    }

    public LodgeZone ZoneAt(Vector2 world)
    {
        int i = CellIndex(world);
        if (i < 0) return LodgeZone.Outdoors;
        switch (cells[i])
        {
            case '#': return LodgeZone.Wall;
            case '.':
            case 'Y': return LodgeZone.Outdoors;
            case 'G':
            case 'L': return LodgeZone.Lobby;
            case 'V': return LodgeZone.Living;
            case 'K': return LodgeZone.Kitchen;
            case 'B': return LodgeZone.Bath;
            case 'C': return LodgeZone.Corridor;
            default: return LodgeZone.GuestRoom;
        }
    }

    public static string ZoneName(LodgeZone zone, int room)
    {
        switch (zone)
        {
            case LodgeZone.GuestRoom: return (room + 1) + " 號客房";
            case LodgeZone.Lobby: return "山莊大廳";
            case LodgeZone.Living: return "交誼客廳";
            case LodgeZone.Kitchen: return "廚房與儲藏室";
            case LodgeZone.Bath: return "山莊浴室";
            case LodgeZone.Outdoors: return "大門外雪地";
            default: return "山莊走廊";
        }
    }
}

/// <summary>9 種客房裝潢主題（themes.json）。座標相對於客房地板左上角。</summary>
[Serializable]
public class LodgeThemes
{
    [Serializable]
    public class Theme
    {
        public string id;
        public int index;
        public float pcx, pcy, sx, sy;
        public LodgePlan.Prop[] props;
        public LodgePlan.Prop[] walls;
        public LodgePlan.LightPx[] lights;
    }

    public Theme[] items;
}

/// <summary>道具動畫定義（props_defs.json）。</summary>
[Serializable]
public class PropDefs
{
    [Serializable]
    public class Def
    {
        public string n;
        public int frames;
        public float ms;
        public int wall;
    }

    public Def[] items;
}
