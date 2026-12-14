namespace Wasteland.Sim
{
    /// <summary>Stats for a kind of unit. Will move to data files once there are more than a couple.</summary>
    public sealed class UnitArchetype
    {
        public readonly int TypeId;
        public readonly string Name;
        public readonly Fix Speed;   // world units per second
        public readonly Fix Radius;  // world units

        public UnitArchetype(int typeId, string name, Fix speed, Fix radius)
        {
            TypeId = typeId;
            Name = name;
            Speed = speed;
            Radius = radius;
        }

        public static readonly UnitArchetype ScoutBike = new UnitArchetype(1, "Scout bike", Fix.FromInt(9), Fix.Ratio(1, 2));
        public static readonly UnitArchetype GunTruck = new UnitArchetype(2, "Gun truck", Fix.Ratio(11, 2), Fix.Ratio(9, 10));

        public static UnitArchetype ById(int typeId) => typeId == ScoutBike.TypeId ? ScoutBike : GunTruck;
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

        public bool HasMoveTarget;
        public FixVec2 MoveTarget;

        public SimUnit(int id, int owner, UnitArchetype type, FixVec2 position)
        {
            Id = id;
            Owner = owner;
            Type = type;
            Position = position;
            PreviousPosition = position;
        }

        public bool IsMoving => HasMoveTarget;
    }
}
