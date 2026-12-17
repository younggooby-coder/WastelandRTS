namespace Wasteland
{
    /// <summary>
    /// Display names for the players in the current match (set by the lobby: your name, "Bot 3", an online
    /// player's name). Anything unnamed shows as "Player N".
    /// </summary>
    public static class PlayerNames
    {
        static string[] names = new string[0];

        public static void Set(string[] list) => names = list ?? new string[0];

        public static string Of(int player) =>
            player >= 0 && player < names.Length && !string.IsNullOrEmpty(names[player]) ? names[player] : "Player " + (player + 1);
    }
}
