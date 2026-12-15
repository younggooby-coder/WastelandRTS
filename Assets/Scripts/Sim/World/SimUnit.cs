using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>Stats for a kind of unit. Will move to data files once there are more than a couple.</summary>
    public sealed class UnitArchetype
    {
        public readonly int TypeId;
        public readonly string Name;
        public readonly Fix Speed;         // world units per second
        public readonly Fix Radius;        // world units
        public readonly Fix AcquireRange;  // attack-move halts when an enemy comes this close

        public UnitArchetype(int typeId, string name, Fix speed, Fix radius, Fix acquireRange)
        {
            TypeId = typeId;
            Name = name;
            Speed = speed;
            Radius = radius;
            AcquireRange = acquireRange;
        }

        public static readonly UnitArchetype ScoutBike = new UnitArchetype(1, "Scout bike", Fix.FromInt(9), Fix.Ratio(1, 2), Fix.FromInt(12));
        public static readonly UnitArchetype GunTruck = new UnitArchetype(2, "Gun truck", Fix.Ratio(11, 2), Fix.Ratio(9, 10), Fix.FromInt(10));

        public static UnitArchetype ById(int typeId) => typeId == ScoutBike.TypeId ? ScoutBike : GunTruck;
    }

    public enum OrderType
    {
        Move = 1,
        AttackMove = 2
    }

    /// <summary>One queued order. Units work through their list front to back (Shift-click adds to the end).</summary>
    public sealed class UnitOrder
    {
        public OrderType Type;
        public FixVec2 Target;      // this unit's own spot in the group's formation
        public int GoalX, GoalY;    // the group's shared goal tile (one flow field for the whole group)
        public int GroupId;         // every unit given this order by the same command shares it
        public Fix GroupRadius;     // how spread out the group's formation is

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

        /// <summary>Group of the last order this unit finished; arriving groupmates stop when they bump into it.</summary>
        public int LastGroupId;

        /// <summary>Set during separation when this unit touched a groupmate that has already arrived.</summary>
        public bool TouchedArrivedGroupmate;

        /// <summary>Ticks in a row this unit has barely moved while trying to.</summary>
        public int StuckTicks;

        public SimUnit(int id, int owner, UnitArchetype type, FixVec2 position)
        {
            Id = id;
            Owner = owner;
            Type = type;
            Position = position;
            PreviousPosition = position;
        }

        public UnitOrder CurrentOrder => Orders.Count > 0 ? Orders[0] : null;
        public bool HasOrders => Orders.Count > 0;
        public bool IsMoving => Orders.Count > 0 && !Engaged;
    }
}
