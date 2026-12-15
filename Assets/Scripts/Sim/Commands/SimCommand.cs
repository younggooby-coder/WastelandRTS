using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Wasteland.Sim
{
    public enum CommandType
    {
        Move = 1,
        Stop = 2,
        AttackMove = 3
    }

    /// <summary>
    /// An order from a player (or the AI), stamped with the tick it runs on.
    /// Commands are the ONLY way anything outside the simulation changes it, which is what makes
    /// replays and lockstep multiplayer possible: same seed + same commands = same game.
    /// </summary>
    public sealed class SimCommand
    {
        public int Tick;        // the tick this command executes on
        public int Player;      // who issued it
        public int Sequence;    // order among this player's commands (set by the issuer)
        public CommandType Type;
        public bool Queued;     // Shift: add to the end of the units' orders instead of replacing them
        public FixVec2 Target;
        public int[] UnitIds = Array.Empty<int>();

        public static SimCommand Move(int player, IEnumerable<int> unitIds, FixVec2 target, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.Move, Target = target, Queued = queued, UnitIds = ToSortedArray(unitIds) };

        public static SimCommand AttackMove(int player, IEnumerable<int> unitIds, FixVec2 target, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.AttackMove, Target = target, Queued = queued, UnitIds = ToSortedArray(unitIds) };

        public static SimCommand Stop(int player, IEnumerable<int> unitIds) =>
            new SimCommand { Player = player, Type = CommandType.Stop, UnitIds = ToSortedArray(unitIds) };

        static int[] ToSortedArray(IEnumerable<int> ids)
        {
            var list = new List<int>(ids);
            list.Sort();
            return list.ToArray();
        }

        // ---------- Text form, used by replay files: "tick player sequence type targetXRaw targetYRaw id,id,id flags" ----------

        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append(Tick.ToString(CultureInfo.InvariantCulture)).Append(' ');
            sb.Append(Player.ToString(CultureInfo.InvariantCulture)).Append(' ');
            sb.Append(Sequence.ToString(CultureInfo.InvariantCulture)).Append(' ');
            sb.Append(((int)Type).ToString(CultureInfo.InvariantCulture)).Append(' ');
            sb.Append(Target.X.Raw.ToString(CultureInfo.InvariantCulture)).Append(' ');
            sb.Append(Target.Y.Raw.ToString(CultureInfo.InvariantCulture)).Append(' ');
            for (int i = 0; i < UnitIds.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(UnitIds[i].ToString(CultureInfo.InvariantCulture));
            }
            if (UnitIds.Length == 0) sb.Append('-');
            sb.Append(' ').Append(Queued ? '1' : '0');
            return sb.ToString();
        }

        public static bool TryParse(string line, out SimCommand command)
        {
            command = null;
            var parts = line.Trim().Split(' ');
            if (parts.Length != 7 && parts.Length != 8) return false;
            var inv = CultureInfo.InvariantCulture;
            try
            {
                var c = new SimCommand
                {
                    Tick = int.Parse(parts[0], inv),
                    Player = int.Parse(parts[1], inv),
                    Sequence = int.Parse(parts[2], inv),
                    Type = (CommandType)int.Parse(parts[3], inv),
                    Target = new FixVec2(Fix.FromRaw(long.Parse(parts[4], inv)), Fix.FromRaw(long.Parse(parts[5], inv))),
                    Queued = parts.Length == 8 && parts[7] == "1"
                };
                if (parts[6] != "-")
                {
                    var ids = parts[6].Split(',');
                    c.UnitIds = new int[ids.Length];
                    for (int i = 0; i < ids.Length; i++) c.UnitIds[i] = int.Parse(ids[i], inv);
                }
                command = c;
                return true;
            }
            catch (FormatException) { return false; }
            catch (OverflowException) { return false; }
        }

        public SimCommand Clone() => new SimCommand
        {
            Tick = Tick, Player = Player, Sequence = Sequence, Type = Type, Queued = Queued, Target = Target, UnitIds = (int[])UnitIds.Clone()
        };
    }
}
