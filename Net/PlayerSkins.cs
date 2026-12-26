using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

/// <summary>
/// 角色外觀選擇：以玩家屬性 wh_skin 同步，同一房間內不重複。
/// 本機記住上次選擇的外觀，載入畫面與大廳都會使用。
/// </summary>
public static class PlayerSkins
{
    public const string PropKey = "wh_skin";
    private const string PrefKey = "wh_skin";

    public static int Preferred
    {
        get
        {
            if (!PlayerPrefs.HasKey(PrefKey)) PlayerPrefs.SetInt(PrefKey, Random.Range(1, WhArt.SkinCount + 1));
            return WhArt.ClampSkin(PlayerPrefs.GetInt(PrefKey));
        }
        set { PlayerPrefs.SetInt(PrefKey, WhArt.ClampSkin(value)); }
    }

    public static int Of(Player p)
    {
        object v;
        return p != null && p.CustomProperties.TryGetValue(PropKey, out v) && v is int ? (int)v : 0;
    }

    public static bool IsTaken(int skin, Player except)
    {
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (p.ActorNumber != (except != null ? except.ActorNumber : 0) && Of(p) == skin) return true;
        }
        return false;
    }

    /// <summary>設定本地外觀。</summary>
    public static void Choose(int skin)
    {
        Preferred = skin;
        PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { PropKey, skin } });
    }

    /// <summary>
    /// 確保本地外觀有效且不與他人重複。衝突時由 ActorNumber 較大的一方讓出，雙方不會同時改來改去。
    /// </summary>
    public static void EnsureUnique()
    {
        if (!PhotonNetwork.InRoom) return;
        Player me = PhotonNetwork.LocalPlayer;
        int mine = Of(me);
        bool conflict = mine < 1 || mine > WhArt.SkinCount;
        if (!conflict)
        {
            foreach (Player p in PhotonNetwork.PlayerListOthers)
            {
                if (Of(p) == mine && p.ActorNumber < me.ActorNumber) conflict = true;
            }
            if (!conflict) return;
        }
        int want = mine >= 1 ? mine : Preferred;
        for (int i = 0; i < WhArt.SkinCount; i++)
        {
            int candidate = (want - 1 + i) % WhArt.SkinCount + 1;
            if (IsTaken(candidate, me)) continue;
            PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { PropKey, candidate } });
            return;
        }
    }

    /// <summary>開局時的外觀配置：採用各玩家的選擇，缺漏或重複者補上未使用的外觀。</summary>
    public static int[] Resolve(IList<Player> players, int[] fallback)
    {
        int[] result = new int[players.Count];
        HashSet<int> used = new HashSet<int>();
        for (int i = 0; i < players.Count; i++)
        {
            int s = Of(players[i]);
            if (s < 1 || s > WhArt.SkinCount || !used.Add(s)) s = 0;
            result[i] = s;
        }
        for (int i = 0; i < players.Count; i++)
        {
            if (result[i] != 0) continue;
            int s = i < fallback.Length ? fallback[i] : 1;
            for (int k = 0; k < WhArt.SkinCount && !used.Add(s); k++) s = s % WhArt.SkinCount + 1;
            result[i] = s;
        }
        return result;
    }
}
