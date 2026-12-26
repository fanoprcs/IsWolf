using System;
using System.Collections.Generic;

public struct VictoryResult
{
    public bool HasWinner;
    public Faction Winner;
    public string Reason;

    public static VictoryResult None
    {
        get { return new VictoryResult { HasWinner = false, Winner = Faction.None, Reason = string.Empty }; }
    }
}

public struct VoteResolution
{
    public bool HasExiled;
    public int ExiledSlotIndex;
    public int MaxVotes;
    public bool IsTie;
    public int SkipCount;
    public int[] VoteCountsBySlot;
}

/// <summary>
/// 咆哮山莊核心純邏輯規則（不依賴 MonoBehaviour 與 Photon，便於 EditMode 單元測試與多端一致驗證）。
/// </summary>
public static class GameRules
{
    /// <summary>
    /// 根據實際玩家人數產生洗牌後的職業表（9 人為標準局：3狼/1工程/1醫/1獵/3旅人；1~8 人依比例縮放）。
    /// </summary>
    public static Careers[] AllocateCareers(int playerCount, int seed, Careers? soloOverride = null)
    {
        if (playerCount <= 0)
        {
            return new Careers[0];
        }

        if (playerCount == 1)
        {
            return new Careers[] { soloOverride ?? Careers.wolf };
        }

        List<Careers> pool = new List<Careers>(playerCount);
        switch (playerCount)
        {
            case 2:
                pool.Add(Careers.wolf);
                pool.Add(Careers.doctor);
                break;
            case 3:
                pool.Add(Careers.wolf);
                pool.Add(Careers.engineer);
                pool.Add(Careers.doctor);
                break;
            case 4:
                pool.Add(Careers.wolf);
                pool.Add(Careers.engineer);
                pool.Add(Careers.doctor);
                pool.Add(Careers.hunter);
                break;
            case 5:
                pool.Add(Careers.wolf);
                pool.Add(Careers.engineer);
                pool.Add(Careers.doctor);
                pool.Add(Careers.hunter);
                pool.Add(Careers.human);
                break;
            case 6:
                pool.Add(Careers.wolf);
                pool.Add(Careers.wolf);
                pool.Add(Careers.engineer);
                pool.Add(Careers.doctor);
                pool.Add(Careers.hunter);
                pool.Add(Careers.human);
                break;
            case 7:
                pool.Add(Careers.wolf);
                pool.Add(Careers.wolf);
                pool.Add(Careers.engineer);
                pool.Add(Careers.doctor);
                pool.Add(Careers.hunter);
                pool.Add(Careers.human);
                pool.Add(Careers.human);
                break;
            case 8:
                pool.Add(Careers.wolf);
                pool.Add(Careers.wolf);
                pool.Add(Careers.engineer);
                pool.Add(Careers.doctor);
                pool.Add(Careers.hunter);
                pool.Add(Careers.human);
                pool.Add(Careers.human);
                pool.Add(Careers.human);
                break;
            default:
                // 9 人正式規格（若超過 9 人則補旅人）
                pool.Add(Careers.wolf);
                pool.Add(Careers.wolf);
                pool.Add(Careers.wolf);
                pool.Add(Careers.engineer);
                pool.Add(Careers.doctor);
                pool.Add(Careers.hunter);
                while (pool.Count < playerCount)
                {
                    pool.Add(Careers.human);
                }
                break;
        }

        Shuffle(pool, new Random(seed));
        return pool.ToArray();
    }

    /// <summary>
    /// 產生不重複的外觀 ID（1..9）洗牌結果。
    /// </summary>
    public static int[] AllocateSkins(int playerCount, int seed)
    {
        List<int> skins = new List<int>(GameConfig.MaxPlayers);
        for (int i = 1; i <= GameConfig.MaxPlayers; i++)
        {
            skins.Add(i);
        }
        Shuffle(skins, new Random(seed ^ 0x5F3759DF));

        int count = Math.Min(playerCount, skins.Count);
        int[] result = new int[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = skins[i];
        }
        return result;
    }

    /// <summary>
    /// 產生每位玩家分配到的實體客房索引（0..8），確保每位玩家擁有專屬客房。
    /// </summary>
    public static int[] AllocateRoomIndices(int playerCount, int seed)
    {
        List<int> rooms = new List<int>(GameConfig.MaxRooms);
        for (int i = 0; i < GameConfig.MaxRooms; i++)
        {
            rooms.Add(i);
        }
        Shuffle(rooms, new Random(seed ^ 0x1337BEEF));

        int count = Math.Min(playerCount, rooms.Count);
        int[] result = new int[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = rooms[i];
        }
        return result;
    }

    /// <summary>
    /// 產生 9 間客房外觀主題的確定性洗牌（0..8 對應 room1..room9 貼圖風格）。
    /// </summary>
    public static int[] ShuffleRoomThemes(int seed)
    {
        List<int> themes = new List<int>(GameConfig.MaxRooms);
        for (int i = 0; i < GameConfig.MaxRooms; i++)
        {
            themes.Add(i);
        }
        Shuffle(themes, new Random(seed ^ 0x2468ACE1));
        return themes.ToArray();
    }

    /// <summary>
    /// 確定性地決定最終山莊地圖模板（Random 會依 seed 挑選三種箱庭佈局之一）。
    /// </summary>
    public static MapLayoutMode ResolveMapLayout(MapLayoutMode requestedMode, int seed)
    {
        if (requestedMode != MapLayoutMode.Random)
        {
            return requestedMode;
        }
        int pick = Math.Abs(seed) % 3;
        return (MapLayoutMode)(pick + 1);
    }

    /// <summary>
    /// 確保狼人陣營永遠有一位存活的狼人領袖；若原領袖陣亡則自動由下一位存活狼人繼承。
    /// 回傳目前領袖的 ActorNumber（無存活狼人則回傳 -1）。
    /// </summary>
    public static int EnsureWolfLeader(IList<PlayerSlotData> players)
    {
        if (players == null) return -1;

        PlayerSlotData currentLeader = null;
        for (int i = 0; i < players.Count; i++)
        {
            PlayerSlotData p = players[i];
            if (p.IsWolf && p.IsWolfLeader)
            {
                if (p.IsAlive)
                {
                    currentLeader = p;
                }
                else
                {
                    p.IsWolfLeader = false;
                }
            }
        }

        if (currentLeader != null)
        {
            return currentLeader.ActorNumber;
        }

        for (int i = 0; i < players.Count; i++)
        {
            PlayerSlotData p = players[i];
            if (p.IsWolf && p.IsAlive)
            {
                p.IsWolfLeader = true;
                return p.ActorNumber;
            }
        }

        return -1;
    }

    /// <summary>
    /// 依咆哮山莊規則判定勝負：
    /// 1. 單人測試局不自動結束，以便測試地圖與能力。
    /// 2. 狼人全數陣亡 -> 旅人陣營勝。
    /// 3. 存活狼人 >= 存活旅人 -> 狼人陣營勝。
    /// 4. 第五天白天且存活旅人 > 存活狼人 -> 旅人陣營勝。
    /// </summary>
    public static VictoryResult EvaluateVictory(IList<PlayerSlotData> players, int currentDay, GamePhase currentPhase)
    {
        if (players == null || players.Count <= 1)
        {
            return VictoryResult.None;
        }

        int aliveWolves = 0;
        int aliveTravelers = 0;

        for (int i = 0; i < players.Count; i++)
        {
            if (!players[i].IsAlive) continue;
            if (players[i].IsWolf) aliveWolves++;
            else aliveTravelers++;
        }

        if (aliveWolves == 0)
        {
            return new VictoryResult
            {
                HasWinner = true,
                Winner = Faction.Travelers,
                Reason = "所有潛伏在山莊中的熱沃當狼人皆已被消滅！旅人陣營獲得勝利！"
            };
        }

        if (aliveWolves >= aliveTravelers)
        {
            return new VictoryResult
            {
                HasWinner = true,
                Winner = Faction.Werewolves,
                Reason = "狼人數量已壓倒倖存旅人！暴風雪中的山莊徹底淪陷，狼人陣營獲得勝利！"
            };
        }

        if (currentDay >= GameConfig.VictoryDay && currentPhase == GamePhase.day && aliveTravelers > aliveWolves)
        {
            return new VictoryResult
            {
                HasWinner = true,
                Winner = Faction.Travelers,
                Reason = "暴風雪終於在第五日黎明停歇，倖存旅人成功撐到救援抵達！旅人陣營獲得勝利！"
            };
        }

        return VictoryResult.None;
    }

    /// <summary>
    /// 工程師連線目標合法性檢查：嚴格禁止連線自己所屬房間的電腦！
    /// </summary>
    public static bool CanEngineerConnectToRoom(int engineerRoomIndex, int targetRoomIndex, int totalRooms = GameConfig.MaxRooms)
    {
        if (targetRoomIndex < 0 || targetRoomIndex >= totalRooms) return false;
        if (targetRoomIndex == engineerRoomIndex) return false;
        return true;
    }

    /// <summary>
    /// 檢查該玩家目前是否可執行「狼人領袖破門」。
    /// </summary>
    public static bool CanWolfBreakDoor(PlayerSlotData actor, GamePhase phase, bool wolfTeamUsedBreakTonight, bool isDoorOpen, bool isDoorLocked)
    {
        if (actor == null || !actor.IsAlive) return false;
        if (!actor.IsWolf || !actor.IsWolfLeader) return false;
        if (phase != GamePhase.night) return false;
        if (wolfTeamUsedBreakTonight) return false;
        if (isDoorOpen || !isDoorLocked) return false;
        return true;
    }

    /// <summary>
    /// 檢查玩家是否能直接操作（開/鎖）山莊大門。
    /// 白天：任何存活玩家皆可開關。
    /// 夜晚：非狼人陣營可直接開鎖/開門營救門外放逐者；狼人不可正常開鎖（僅能透過破門能力）。
    /// </summary>
    public static bool CanDirectlyOperateMainGate(PlayerSlotData actor, GamePhase phase, bool isGateLocked)
    {
        if (actor == null || !actor.IsAlive) return false;
        if (phase == GamePhase.day) return true;
        if (phase == GamePhase.night)
        {
            if (!actor.IsWolf) return true;
            return !isGateLocked;
        }
        return false;
    }

    /// <summary>
    /// 檢查獵人目前是否能開槍（僅夜晚、活著、尚未消耗唯一子彈）。
    /// </summary>
    public static bool CanHunterShoot(PlayerSlotData actor, GamePhase phase, bool hasUsedBullet)
    {
        if (actor == null || !actor.IsAlive) return false;
        if (actor.Career != Careers.hunter) return false;
        if (phase != GamePhase.night) return false;
        if (hasUsedBullet) return false;
        return true;
    }

    /// <summary>
    /// 檢查醫生是否能檢驗屍體（白天與夜晚皆可，討論/投票/遺言階段不可）。
    /// </summary>
    public static bool CanDoctorInspect(PlayerSlotData actor, GamePhase phase)
    {
        if (actor == null || !actor.IsAlive) return false;
        if (actor.Career != Careers.doctor) return false;
        return phase == GamePhase.day || phase == GamePhase.night;
    }

    /// <summary>
    /// 檢查玩家是否能拖曳屍體（白天與夜晚皆可，須為存活玩家）。
    /// </summary>
    public static bool CanDragCorpse(PlayerSlotData actor, GamePhase phase)
    {
        if (actor == null || !actor.IsAlive) return false;
        return phase == GamePhase.day || phase == GamePhase.night;
    }

    /// <summary>
    /// 結算投票結果：key = voterSlotIndex, value = targetSlotIndex (-1 表示棄票/Skip)。
    /// 唯一最高票者放逐；平票或全棄票則無人放逐。
    /// </summary>
    public static VoteResolution ResolveVotes(IDictionary<int, int> votesByVoterSlot, int totalSlots)
    {
        int[] counts = new int[Math.Max(1, totalSlots)];
        int skipCount = 0;

        if (votesByVoterSlot != null)
        {
            foreach (var kvp in votesByVoterSlot)
            {
                int target = kvp.Value;
                if (target >= 0 && target < counts.Length)
                {
                    counts[target]++;
                }
                else
                {
                    skipCount++;
                }
            }
        }

        int maxVotes = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] > maxVotes)
            {
                maxVotes = counts[i];
            }
        }

        List<int> leaders = new List<int>();
        if (maxVotes > 0)
        {
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] == maxVotes)
                {
                    leaders.Add(i);
                }
            }
        }

        bool hasUniqueWinner = maxVotes > 0 && leaders.Count == 1;
        return new VoteResolution
        {
            HasExiled = hasUniqueWinner,
            ExiledSlotIndex = hasUniqueWinner ? leaders[0] : -1,
            MaxVotes = maxVotes,
            IsTie = maxVotes > 0 && leaders.Count > 1,
            SkipCount = skipCount,
            VoteCountsBySlot = counts
        };
    }

    private static void Shuffle<T>(IList<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            T tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }
}
