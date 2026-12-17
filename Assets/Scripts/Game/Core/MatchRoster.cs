using System.Collections.Generic;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Who's in a match before it starts: one slot per player (a person or a bot), each on a team. The offline
    /// lobby edits one; the online room builds one from its players. ApplyTo writes it into a MatchSetup, so every
    /// machine (and every replay) builds the same match from it.
    /// </summary>
    public sealed class MatchRoster
    {
        /// <summary>Most players the lobbies offer for now (the simulation itself goes to SimWorld.MaxPlayers).</summary>
        public const int LobbyMax = 8;

        public sealed class Slot
        {
            public string Name;
            public bool Bot;
            public int Team;     // 0-based
            public string Id;    // online: the lobby player id; null for local players and bots
        }

        public readonly List<Slot> Slots = new List<Slot>();

        /// <summary>How many teams the players are split into (Slots.Count = free-for-all).</summary>
        public int TeamCount = 2;

        public int Count => Slots.Count;

        /// <summary>A new offline roster: you against one bot.</summary>
        public static MatchRoster Practice(string myName)
        {
            var r = new MatchRoster();
            r.Slots.Add(new Slot { Name = string.IsNullOrEmpty(myName) ? "You" : myName });
            r.AddBot();
            return r;
        }

        public bool CanAddBot => Slots.Count < LobbyMax;

        public void AddBot()
        {
            if (!CanAddBot) return;
            bool wasFreeForAll = FreeForAll;
            Slots.Add(new Slot { Bot = true, Name = NextBotName() });
            if (wasFreeForAll) TeamCount = Slots.Count; // stay free-for-all
            Rebalance();
        }

        public void Remove(int index)
        {
            if (index < 0 || index >= Slots.Count || Slots.Count <= 2) return;
            Slots.RemoveAt(index);
            if (TeamCount > Slots.Count) TeamCount = Slots.Count;
            for (int i = 0; i < Slots.Count; i++) if (Slots[i].Team >= TeamCount) Slots[i].Team = i % TeamCount;
        }

        string NextBotName()
        {
            for (int n = 1; ; n++)
            {
                string name = "Bot " + n;
                if (!Slots.Exists(s => s.Name == name)) return name;
            }
        }

        /// <summary>Sets the number of teams (2 up to the player count; the player count = free-for-all) and deals the
        /// players out round-robin: 1st, 2nd, 3rd... player to team 1, 2, 3...</summary>
        public void SetTeamCount(int teams)
        {
            if (teams < 2) teams = 2;
            if (teams > Slots.Count) teams = Slots.Count;
            TeamCount = teams;
            Rebalance();
        }

        void Rebalance()
        {
            if (TeamCount < 2) TeamCount = 2;
            if (TeamCount > Slots.Count) TeamCount = Slots.Count;
            for (int i = 0; i < Slots.Count; i++) Slots[i].Team = i % TeamCount;
        }

        /// <summary>Moves one player to the next team (wrapping round).</summary>
        public void CycleTeam(int index, int step = 1)
        {
            if (index < 0 || index >= Slots.Count) return;
            Slots[index].Team = ((Slots[index].Team + step) % TeamCount + TeamCount) % TeamCount;
        }

        public bool FreeForAll => TeamCount >= Slots.Count;

        /// <summary>Whether at least two teams have someone on them (otherwise there's no one to fight).</summary>
        public bool IsPlayable
        {
            get
            {
                if (Slots.Count < 2) return false;
                int first = Slots[0].Team;
                foreach (var s in Slots) if (s.Team != first) return true;
                return false;
            }
        }

        public string Describe()
        {
            if (FreeForAll) return Slots.Count == 2 ? "1 vs 1" : "Free for all (" + Slots.Count + " players)";
            var sizes = new int[TeamCount];
            foreach (var s in Slots) sizes[s.Team]++;
            var parts = new List<string>();
            foreach (int n in sizes) if (n > 0) parts.Add(n.ToString());
            return string.Join(" vs ", parts.ToArray());
        }

        /// <summary>The player count, teams, bots and shared vision, written into a match setup.</summary>
        public void ApplyTo(ref MatchSetup setup)
        {
            setup.Players = Slots.Count;
            setup.Teams = new int[Slots.Count];
            setup.Computer = new bool[Slots.Count];
            for (int i = 0; i < Slots.Count; i++)
            {
                setup.Teams[i] = Slots[i].Team;
                setup.Computer[i] = Slots[i].Bot;
            }
            setup.SharedVision = true; // teammates always share what they see
            int min = MapGrid.MinSizeFor(Slots.Count, setup.MapType);
            if (Slots.Count > 2 && setup.MapWidth < min) { setup.MapWidth = min; setup.MapHeight = min; }
        }

        public string[] Names()
        {
            var names = new string[Slots.Count];
            for (int i = 0; i < Slots.Count; i++) names[i] = Slots[i].Name;
            return names;
        }
    }
}
