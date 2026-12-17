using System.Collections.Generic;

namespace Wasteland.Sim
{
    public enum OrderType
    {
        Move = 1,
        AttackMove = 2,
        Gather = 3,      // workers: harvest a resource node, carry loads home, repeat
        Construct = 4,   // workers: build (or help build) a construction site or pipe
        ReturnCargo = 5, // workers: take what they're carrying to a particular depository
        Attack = 6,      // attack one target (TargetId: unit or building id; a pipe tile is -(tile index + 1))
        Repair = 7       // workers: repair one of your finished buildings (TargetId), paying scrap as they go
    }

    /// <summary>One queued order. Units work through their list front to back (Shift-click adds to the end).</summary>
    public sealed class UnitOrder
    {
        public OrderType Type;
        public FixVec2 Target;      // move orders: this unit's own spot in the group's formation
        public int GoalX, GoalY;    // move orders: the group's shared goal tile (one flow field for the whole group)
        public int GroupId;         // move orders: every unit given this order by the same command shares it
        public Fix GroupRadius;     // move orders: how spread out the group's formation is
        public int TargetId;        // gather: resource node id (0 = nearest one). construct: building or pipe job. return: depository
        public bool Force;          // attack: ordered on purpose, so allowed on the unit's own side's things too

        public bool IsWork => Type == OrderType.Gather || Type == OrderType.Construct || Type == OrderType.ReturnCargo || Type == OrderType.Repair;
        public UnitOrder Clone() => (UnitOrder)MemberwiseClone();
    }

    /// <summary>A unit inside the simulation. Views in Unity read these; they never write to them.</summary>
    public sealed class SimUnit
    {
        public readonly int Id;
        public readonly int Owner;
        public readonly UnitArchetype Type;

        public FixVec2 Position;
        public FixVec2 PreviousPosition; // position at the start of the last tick, for smooth rendering
        public FixVec2 Facing = new FixVec2(Fix.Zero, Fix.One);

        public readonly List<UnitOrder> Orders = new List<UnitOrder>();

        /// <summary>On attack-move and holding because an enemy is in range.</summary>
        public bool Engaged;

        /// <summary>Standing still on purpose this tick: harvesting or constructing.</summary>
        public bool Working;

        /// <summary>Workers: amount being carried home, and of what (null when empty).</summary>
        public int Cargo;
        public ResourceType CargoType;

        /// <summary>Workers: time banked toward the next unit of resource while harvesting, or toward finishing unloading.</summary>
        public Fix GatherProgress;
        public Fix UnloadProgress;

        /// <summary>Group of the last order this unit finished; arriving groupmates stop when they bump into it.</summary>
        public int LastGroupId;
        public int TrainedAt;           // the building that trained it (0 = spawned some other way); for the interface, not hashed

        /// <summary>Set during separation when this unit touched a groupmate that has already arrived.</summary>
        public bool TouchedArrivedGroupmate;
        public int SlideSide;           // blocked by something it can't push: which way it's going round (+1 right, -1 left, 0 not blocked)
        public bool SlideBlocked;       // was blocked this tick (keeps SlideSide while it stays blocked)

        /// <summary>Ticks in a row this unit has barely moved while trying to.</summary>
        public int StuckTicks;
        public int[] UpgradeLevels;     // per UpgradeType.Index: the level this unit has received (kept for good); null = none
        public int HealTargetId;        // mechanics: the unit it's mending this tick (0 = none)
        public int AimId;               // what its turret points at (looks only): its target, or while driving the target
                                        // it would pick if it stood still (turret units only; not part of the game state)
        public bool FetchingScrap;      // building a wall: off filling up with scrap to pay for the next tiles

        // ---- Combat ----
        public Fix Hp;
        public Fix Cooldown;            // seconds until it can fire again
        public Fix AimTime;             // seconds it has stood still (it can only shoot once this reaches the aim time)
        public FixVec2 AimFrom;         // where it was standing when that count started
        public int TargetId;            // what it's shooting at or chasing (0 = nothing)
        public bool Chasing;            // moving toward its target this tick
        public bool HasGuard;           // idle units remember where they stood, and walk back after a chase
        public FixVec2 GuardPosition;
        public bool Holding;            // hold position: while idle, shoot only what's in weapon range, never move

        public SimUnit(int id, int owner, UnitArchetype type, FixVec2 position)
        {
            Id = id;
            Owner = owner;
            Type = type;
            Position = position;
            PreviousPosition = position;
            Hp = type.Hp;
        }

        public UnitOrder CurrentOrder => Orders.Count > 0 ? Orders[0] : null;
        public bool HasOrders => Orders.Count > 0;
        public bool IsMoving => (Orders.Count > 0 && (!Engaged || Orders[0].Type == OrderType.Move) && !Working) || Chasing; // run-and-gun: fights on the move
        public bool IsAlive => Hp > Fix.Zero;
        public bool IsWorker => Type.IsWorker;
    }

    /// <summary>A building or construction site.</summary>
    public sealed class SimBuilding
    {
        public readonly int Id;
        public readonly int Owner;
        public readonly BuildingArchetype Type;
        public readonly int X, Y;              // lower-left tile

        public Fix BuildProgress;              // construction seconds done, up to Type.BuildTime
        public bool IsComplete;

        public readonly List<UnitArchetype> Queue = new List<UnitArchetype>(); // training queue, front first
        public Fix TrainProgress;              // seconds of training done on Queue[0]
        public bool HeadPaid;                  // Queue[0] has been paid for and is in production (the rest are unpaid)
        public bool Paid;                      // construction paid for (sites pay once their pipe is laid and work starts)
        public int[] Dumped;                   // sites: resources scavengers dumped straight in from their loads (the network
                                               // pays only the rest); cancelling the site drops this on the ground
        public int PipeJobId;                  // the pipe placed with this site (0 = none); it's laid before the building is paid for
        public Fix ProductionCarry;            // extractors: fraction of the next unit of output
        public int[] Store;                    // depositories: resources stored here (null otherwise)
        public int NetworkId;                  // 0 while under construction
        public Fix Hp;
        public Fix Cooldown;                   // armed buildings: seconds until the next shot
        public int TargetId;                   // armed buildings: what it's shooting; repair buildings: who it's healing
        public Fix RepairOwed;                 // scrap owed for repairs so far, below one whole unit (paid as it adds up)
        public bool HasRally;
        public FixVec2 Rally;
        public int RallyNodeId;                // rally on a resource node: new workers start gathering there
        public ResearchType Researching;       // the research under way here (paid for), or null
        public Fix ResearchProgress;           // seconds of it done

        public SimBuilding(int id, int owner, BuildingArchetype type, int x, int y)
        {
            Id = id;
            Owner = owner;
            Type = type;
            X = x;
            Y = y;
            Hp = type.Hp;
        }

        public bool IsAlive => Hp > Fix.Zero;
        public int Width => Type.Width;
        public int Height => Type.Height;
        public Fix BuildFraction => Type.BuildTime > Fix.Zero ? Fix.Min(Fix.One, BuildProgress / Type.BuildTime) : Fix.One;

        public FixVec2 Center => new FixVec2(MapGrid.TileSize * X + MapGrid.TileSize * Width / 2,
                                             MapGrid.TileSize * Y + MapGrid.TileSize * Height / 2);
    }

    /// <summary>
    /// A resource source on the map (a wrecked vehicle, a gas station...). Its kind comes from the data file.
    /// It disappears, and stops blocking its tiles, when emptied.
    /// </summary>
    public sealed class ResourceNode
    {
        public readonly int Id;
        public readonly SourceType Type;
        public readonly int X, Y, Width, Height; // tiles
        public int Max;                          // grows when more salvage lands on a pile
        public readonly int RuinIndex;           // which MapGrid.Ruins entry draws it
        public int Amount;
        public int OccupiedBy;                   // extractor building standing on it (0 = free)

        public ResourceNode(int id, SourceType type, int x, int y, int w, int h, int amount, int ruinIndex)
        {
            Id = id;
            Type = type;
            X = x;
            Y = y;
            Width = w;
            Height = h;
            Max = amount;
            Amount = amount;
            RuinIndex = ruinIndex;
        }

        public ResourceType Resource => Type.Resource;
        public bool Endless => Type.Endless;

        public FixVec2 Center => new FixVec2(MapGrid.TileSize * X + MapGrid.TileSize * Width / 2,
                                             MapGrid.TileSize * Y + MapGrid.TileSize * Height / 2);
    }

    /// <summary>
    /// One player's running totals, for reports and the HUD. (What a player can spend isn't here: it's stored
    /// in depositories and belongs to their network. See SimWorld.Networks.)
    /// </summary>
    public sealed class PlayerState
    {
        public readonly int Index;
        public readonly int[] Gathered;   // delivered or refined over the whole match
        public readonly int[] Spent;
        public int UnitsTrained;
        public int BuildingsCompleted;
        public bool CheatInstantBuild;    // debug (offline only): buildings and lines finish the moment they're placed
        public bool CheatFree;            // debug (offline only): nothing costs anything
        public bool[] Researched = new bool[0]; // per ResearchType.Index: finished

        public PlayerState(int index, int resourceCount)
        {
            Index = index;
            Gathered = new int[resourceCount];
            Spent = new int[resourceCount];
        }
    }

    /// <summary>
    /// Buildings joined by pipes (or touching) and owned by one player. They share power and the resources
    /// stored in the network's depositories. Rebuilt whenever a building or pipe is finished.
    /// </summary>
    public sealed class PowerNetwork
    {
        public readonly int Id;
        public readonly int Owner;
        public readonly List<SimBuilding> Buildings = new List<SimBuilding>();     // id order
        public readonly List<SimBuilding> Depositories = new List<SimBuilding>();  // id order
        public int Supply, Demand;
        public int[] UpgradeLevels;     // per UpgradeType.Index: finished granting buildings on this network and on allied
                                        // networks piped to it (1 at most for upgrades that don't stack); null = none
        public int[] OwnUpgradeLevels;  // the same, counting only this network's own buildings
        public readonly List<PowerNetwork> Allies = new List<PowerNetwork>(); // teammates' networks whose pipes touch this
                                        // one (directly or through others), id order. They share upgrades; resources
                                        // can be sent between them. Power and stores stay separate.

        public PowerNetwork(int id, int owner) { Id = id; Owner = owner; }

        /// <summary>1 with enough power, 0 with none, supply/demand in between.</summary>
        public Fix PowerRatio =>
            Demand <= 0 ? Fix.One : Supply <= 0 ? Fix.Zero : Fix.Min(Fix.One, Fix.FromInt(Supply) / Fix.FromInt(Demand));

        public int Stock(int resource)
        {
            int total = 0;
            foreach (var d in Depositories) total += d.Store[resource];
            return total;
        }

        public bool CanAfford(ResourceCost cost)
        {
            for (int r = 0; r < cost.Amounts.Length; r++) if (Stock(r) < cost[r]) return false;
            return true;
        }

        /// <summary>Takes the cost out of the depositories, first depository first.</summary>
        public void Pay(ResourceCost cost)
        {
            for (int r = 0; r < cost.Amounts.Length; r++)
            {
                int left = cost[r];
                foreach (var d in Depositories)
                {
                    int take = d.Store[r] < left ? d.Store[r] : left;
                    d.Store[r] -= take;
                    left -= take;
                    if (left == 0) break;
                }
            }
        }

        public void Refund(ResourceCost cost)
        {
            if (Depositories.Count == 0) return;
            for (int r = 0; r < cost.Amounts.Length; r++) Depositories[0].Store[r] += cost[r];
        }
    }
}
