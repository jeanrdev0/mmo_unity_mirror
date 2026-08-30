namespace MMO.MasterServer.Utils;

public sealed class DataBase
{
    private static readonly Account Admin = new(1, "admin", "admin");

    public Account? ValidateCredentials(string username, string password)
    {
        if (string.Equals(username?.Trim(), Admin.Username, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(password, Admin.Password, StringComparison.Ordinal))
        {
            return Admin;
        }

        return null;
    }

    public sealed record Account(long AccountId, string Username, string Password);
}
