using Photon.Pun;
using Photon.Realtime;

/// <summary>玩家在房內的名字：與先到的人同名時，後到的人加上編號。顯示名字一律用這裡，不直接讀 NickName。</summary>
public static class PlayerNames
{
    /// <summary>加入者改名的同步比加入通知晚到，所以每個人都用同一條規則算出名字，不會先閃過重複的名字。</summary>
    public static string Of(Player player)
    {
        string name = player.NickName;
        if (string.IsNullOrEmpty(name) || name.Trim().Length == 0) name = "旅人";
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (p.ActorNumber < player.ActorNumber && p.NickName == name) return name + "_" + player.ActorNumber;
        }
        return name;
    }

    /// <summary>進房後把自己的名字改成房內的名字。</summary>
    public static void EnsureUnique()
    {
        string name = Of(PhotonNetwork.LocalPlayer);
        if (PhotonNetwork.LocalPlayer.NickName != name) PhotonNetwork.LocalPlayer.NickName = name;
    }
}
