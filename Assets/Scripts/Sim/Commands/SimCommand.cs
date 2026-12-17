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
        AttackMove = 3,
        Gather = 4,         // workers -> resource node (TargetId)
        PlaceBuilding = 5,  // building type (Param) at tile (TileX, TileY); workers build it. TileX2 = 1: also lay the shortest pipe to your network
        BuildPipe = 6,      // L-shaped line from (TileX, TileY) to (TileX2, TileY2); Param bit 0 = vertical leg first, bits 1-2 = pipe/road/wall
        Construct = 7,      // workers help build a site or pipe job (TargetId)
        Train = 8,          // building (TargetId) trains unit type (Param)
        CancelTrain = 9,    // building (TargetId) drops queued unit Param-1 (0: the last one), refunded
        SetRally = 10,      // buildings (UnitIds) send new units to Target (or gather from node TargetId)
        ReturnCargo = 11,   // workers unload at depository (TargetId), then gather from the wreck nearest it
        Attack = 12,        // units attack one target: a unit or building id, or a pipe tile as -(tile index + 1); Param 1 = force (own targets too)
        HoldPosition = 13,  // units stop and stay put: they shoot what comes into weapon range but never chase
        Repair = 14,        // workers repair one of your finished buildings (TargetId), paying scrap as they go
        CancelBuild = 15,   // cancel your unfinished building (TargetId): the network's share is refunded, dumped scrap drops on the ground
        Cheat = 16,         // debug switches for the issuing player: Param bit 0 = instant build, bit 1 = everything free (offline only)
        SendResources = 17, // from your network holding building TargetId to teammate TileX's linked network: TileY of resource Param
        Research = 18,      // building TargetId starts research Param - 1 (paid now); Param 0 cancels what it's researching (refunded)
        Resign = 19         // the player gives up: every unit of theirs dies, their buildings stay (inert), they're out of the match
    }

    /// <summary>
    /// An order from a player (or the AI), stamped with the tick it runs on.
    /// Commands are the ONLY way anything outside the simulation changes it, which is what makes
    /// replays and lockstep multiplayer possible: same seed + same data + same commands = same game.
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
        public int TargetId;
        public int Param;
        public int TileX, TileY, TileX2, TileY2;

        /// <summary>Commands addressed to a building rather than to units (allowed with no units selected).</summary>
        /// <summary>Commands that name no units (they act on a building or the player): they mustn't be dropped as empty.</summary>
        public bool IsBuildingCommand => Type == CommandType.Train || Type == CommandType.CancelTrain || Type == CommandType.SetRally ||
                                         Type == CommandType.CancelBuild || Type == CommandType.Cheat || Type == CommandType.SendResources ||
                                         Type == CommandType.Research || Type == CommandType.Resign;

        public static SimCommand Move(int player, IEnumerable<int> unitIds, FixVec2 target, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.Move, Target = target, Queued = queued, UnitIds = ToSortedArray(unitIds) };

        public static SimCommand AttackMove(int player, IEnumerable<int> unitIds, FixVec2 target, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.AttackMove, Target = target, Queued = queued, UnitIds = ToSortedArray(unitIds) };

        public static SimCommand Stop(int player, IEnumerable<int> unitIds) =>
            new SimCommand { Player = player, Type = CommandType.Stop, UnitIds = ToSortedArray(unitIds) };

        public static SimCommand Repair(int player, IEnumerable<int> workerIds, int buildingId, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.Repair, TargetId = buildingId, Queued = queued, UnitIds = ToSortedArray(workerIds) };

        public static SimCommand HoldPosition(int player, IEnumerable<int> unitIds) =>
            new SimCommand { Player = player, Type = CommandType.HoldPosition, UnitIds = ToSortedArray(unitIds) };

        public static SimCommand Gather(int player, IEnumerable<int> workerIds, int nodeId, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.Gather, TargetId = nodeId, Queued = queued, UnitIds = ToSortedArray(workerIds) };

        public static SimCommand PlaceBuilding(int player, IEnumerable<int> workerIds, int buildingTypeId, int tileX, int tileY, bool queued = false, bool autoPipe = true) =>
            new SimCommand { Player = player, Type = CommandType.PlaceBuilding, Param = buildingTypeId, TileX = tileX, TileY = tileY, TileX2 = autoPipe ? 1 : 0, Queued = queued, UnitIds = ToSortedArray(workerIds) };

        /// <summary>Attack one target. force: also allowed on the player's own units, buildings and pipes (Param 1).</summary>
        public static SimCommand Attack(int player, IEnumerable<int> unitIds, int targetId, bool queued = false, bool force = false) =>
            new SimCommand { Player = player, Type = CommandType.Attack, TargetId = targetId, Queued = queued, UnitIds = ToSortedArray(unitIds), Param = force ? 1 : 0 };

        public static SimCommand ReturnCargo(int player, IEnumerable<int> workerIds, int depositoryId, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.ReturnCargo, TargetId = depositoryId, Queued = queued, UnitIds = ToSortedArray(workerIds) };

        /// <summary>Workers lay a road or wall (or pipe) along the same L-shaped line a pipe takes.</summary>
        /// diagonal: the line may run at 45 degrees (straight leg then diagonal leg; verticalFirst then means diagonal leg first).
        public static SimCommand BuildLine(int player, IEnumerable<int> workerIds, LineKind kind, int x1, int y1, int x2, int y2, bool verticalFirst, bool queued = false,
                                           bool diagonal = false, bool routed = false) =>
            new SimCommand { Player = player, Type = CommandType.BuildPipe, TileX = x1, TileY = y1, TileX2 = x2, TileY2 = y2,
                             Param = (verticalFirst ? 1 : 0) | ((int)kind << 1) | (diagonal ? 8 : 0) | (routed ? 16 : 0), Queued = queued, UnitIds = ToSortedArray(workerIds) };

        public static SimCommand BuildPipe(int player, IEnumerable<int> workerIds, int x1, int y1, int x2, int y2, bool verticalFirst, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.BuildPipe, TileX = x1, TileY = y1, TileX2 = x2, TileY2 = y2, Param = verticalFirst ? 1 : 0, Queued = queued, UnitIds = ToSortedArray(workerIds) };

        public static SimCommand Construct(int player, IEnumerable<int> workerIds, int targetId, bool queued = false) =>
            new SimCommand { Player = player, Type = CommandType.Construct, TargetId = targetId, Queued = queued, UnitIds = ToSortedArray(workerIds) };

        public static SimCommand Train(int player, int buildingId, int unitTypeId) =>
            new SimCommand { Player = player, Type = CommandType.Train, TargetId = buildingId, Param = unitTypeId };

        /// <summary>Drops a queued unit, refunded if it was already paid for: the one at queueIndex, or the last one when -1.</summary>
        public static SimCommand CancelTrain(int player, int buildingId, int queueIndex = -1) =>
            new SimCommand { Player = player, Type = CommandType.CancelTrain, TargetId = buildingId, Param = queueIndex + 1 };

        public static SimCommand Cheat(int player, bool instantBuild, bool free) =>
            new SimCommand { Player = player, Type = CommandType.Cheat, Param = (instantBuild ? 1 : 0) | (free ? 2 : 0) };

        /// <summary>Send a teammate resources from the network holding one of your buildings to their network piped to it.</summary>
        public static SimCommand SendResources(int player, int fromBuildingId, int toPlayer, int resource, int amount) =>
            new SimCommand { Player = player, Type = CommandType.SendResources, TargetId = fromBuildingId, TileX = toPlayer, Param = resource, TileY = amount };

        /// <summary>The player resigns (also sent by the host for a player who drops out of an online match).</summary>
        public static SimCommand Resign(int player) => new SimCommand { Player = player, Type = CommandType.Resign };

        /// <summary>Start a research at a building (research null: cancel the one under way there).</summary>
        public static SimCommand Research(int player, int buildingId, ResearchType research) =>
            new SimCommand { Player = player, Type = CommandType.Research, TargetId = buildingId, Param = research != null ? research.Index + 1 : 0 };

        public static SimCommand CancelBuild(int player, int buildingId) =>
            new SimCommand { Player = player, Type = CommandType.CancelBuild, TargetId = buildingId };

        public static SimCommand SetRally(int player, IEnumerable<int> buildingIds, FixVec2 target, int nodeId) =>
            new SimCommand { Player = player, Type = CommandType.SetRally, Target = target, TargetId = nodeId, UnitIds = ToSortedArray(buildingIds) };

        static int[] ToSortedArray(IEnumerable<int> ids)
        {
            var list = new List<int>(ids);
            list.Sort();
            return list.ToArray();
        }

        // ---------- Text form, used by replay files ----------
        // "tick player sequence type targetXRaw targetYRaw id,id,id flags targetId param tileX tileY tileX2 tileY2"

        public string Serialize()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(Tick.ToString(inv)).Append(' ');
            sb.Append(Player.ToString(inv)).Append(' ');
            sb.Append(Sequence.ToString(inv)).Append(' ');
            sb.Append(((int)Type).ToString(inv)).Append(' ');
            sb.Append(Target.X.Raw.ToString(inv)).Append(' ');
            sb.Append(Target.Y.Raw.ToString(inv)).Append(' ');
            for (int i = 0; i < UnitIds.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(UnitIds[i].ToString(inv));
            }
            if (UnitIds.Length == 0) sb.Append('-');
            sb.Append(' ').Append(Queued ? '1' : '0');
            foreach (int v in new[] { TargetId, Param, TileX, TileY, TileX2, TileY2 }) sb.Append(' ').Append(v.ToString(inv));
            return sb.ToString();
        }

        public static bool TryParse(string line, out SimCommand command)
        {
            command = null;
            var parts = line.Trim().Split(' ');
            if (parts.Length != 14) return false;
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
                    Queued = parts[7] == "1",
                    TargetId = int.Parse(parts[8], inv),
                    Param = int.Parse(parts[9], inv),
                    TileX = int.Parse(parts[10], inv),
                    TileY = int.Parse(parts[11], inv),
                    TileX2 = int.Parse(parts[12], inv),
                    TileY2 = int.Parse(parts[13], inv)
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

        public SimCommand Clone()
        {
            var c = (SimCommand)MemberwiseClone();
            c.UnitIds = (int[])UnitIds.Clone();
            return c;
        }
    }
}
