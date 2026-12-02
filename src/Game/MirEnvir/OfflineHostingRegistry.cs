using System.Collections.Concurrent;
using System.Security.Cryptography;
using Server.MirDatabase;

namespace Server.MirEnvir;

public sealed record OfflineHostingCredential(int AccountId, int CharacterId, string Account, string Password);

public static class OfflineHostingRegistry
{
    private static readonly ConcurrentDictionary<int, OfflineHostingCredential> Credentials = new();
    private static readonly ConcurrentDictionary<int, (string Token, DateTimeOffset Expires)> ExpectedLogins = new();

    public static void Set(AccountInfo account, CharacterInfo character, string password) =>
        Credentials[character.Index] = new(account.Index, character.Index, account.AccountID, password);

    public static bool TryGet(int characterId, out OfflineHostingCredential credential) => Credentials.TryGetValue(characterId, out credential!);
    public static void Remove(int characterId) => Credentials.TryRemove(characterId, out _);
    public static void Clear() { Credentials.Clear(); ExpectedLogins.Clear(); }
    public static void RemoveAccount(int accountId)
    {
        foreach (var (characterId, credential) in Credentials)
            if (credential.AccountId == accountId) Credentials.TryRemove(characterId, out _);
        ExpectedLogins.TryRemove(accountId, out _);
    }
    public static string ExpectLogin(int accountId)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        ExpectedLogins[accountId] = (token, DateTimeOffset.UtcNow.AddSeconds(30));
        return token;
    }
    public static bool ClaimLogin(int accountId, string token)
    {
        lock (ExpectedLogins)
        {
            if (!ExpectedLogins.TryGetValue(accountId, out var expected) || expected.Expires < DateTimeOffset.UtcNow ||
                !CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(expected.Token), System.Text.Encoding.ASCII.GetBytes(token))) return false;
            return ExpectedLogins.TryRemove(accountId, out _);
        }
    }
    public static void CancelExpectedLogin(int accountId) => ExpectedLogins.TryRemove(accountId, out _);
}
