using Crystal.Native;
using System.Text.Json;
using S = ServerPackets;

public partial class Main
{
    private string settingsBaseFile = "";

    private void CharacterSettingsPacket(Packet packet)
    {
        if (packet is S.HeroInformation) return;
        if (packet is not S.UserInformation && packet is not (S.Disconnect or S.LogOutSuccess or S.ReturnToLogin)) return;
        if (!settingsSaveTimer.IsStopped()) SaveSettings();
        settingsSaveTimer.Stop();
        if (packet is not S.UserInformation user) { settingsFile = ""; return; }
        settingsFile = ClientPreferences.CharacterFile(settingsBaseFile, serverAddress, Assets.GameVersion, user.RealId);
        var error = "";
        var next = new ClientPreferences();
        try
        {
            if (File.Exists(settingsFile))
            {
                if (new FileInfo(settingsFile).Length > 524288) throw new InvalidDataException("设置文件超过512KB。");
                next = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(settingsFile)) ?? throw new InvalidDataException("设置文件为空。");
                next.Normalize();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        { error = "读取角色设置失败，已使用默认值：" + exception.Message; Log(error, ChatType.Hint); }
        preferences = next;
        itemRuleDraft = new(preferences.ItemRules, StringComparer.OrdinalIgnoreCase);
        recycleRejected.Clear(); ApplyPreferences();
        loadingSettings = true;
        try { FillClassSettings(); }
        finally { loadingSettings = false; }
        settingsSaveTimer.Stop();
        SettingsNotice(error.Length > 0 ? error : $"当前角色：{user.Name} · 更改后自动保存。");
    }
}
