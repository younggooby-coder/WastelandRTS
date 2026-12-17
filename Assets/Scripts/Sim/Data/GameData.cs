using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Wasteland.Sim
{
    /// <summary>A resource players stockpile, e.g. scrap or gas ([resource key] sections).</summary>
    public sealed class ResourceType
    {
        public int Index;           // 0-based slot in every resource array
        public string Key;
        public string Name;
        public int Start;           // banked at match start
        public float R = 1f, G = 1f, B = 1f; // HUD colour only, never used by the rules
    }

    /// <summary>
    /// Something on the map that yields a resource ([source key] sections): either hauled by workers
    /// (a wrecked vehicle) or extracted by a building placed on top (a gas deposit under a refinery).
    /// </summary>
    public sealed class SourceType
    {
        public int TypeId;          // 1-based
        public string Key;
        public string Name;
        public ResourceType Resource;     // null for a site that yields nothing (harvest = none)
        public bool HarvestedByWorkers;   // false: needs its extractor building on top
        public string ExtractorKey;       // harvest = building: which building (none for a site)
        public int Amount;          // how much each one holds; 0 = never runs out
        public int StartAmount;     // for the ones placed beside each base (defaults to Amount)
        public int Carry;           // workers: brought home per trip
        public Fix GatherTime;      // workers: seconds to fill up
        public int Width = 1, Height = 1; // tiles
        public bool Blocks;               // units must go around it
        public bool PerTile;              // per_tile = yes: 'amount' is per tile of the thing's footprint (ruins)
        public int BaseAmount;            // base_amount: per_tile sources hold this on top of amount x tiles (ruins)
        public int[] Amounts;             // amounts = 60 100 ...: scattered ones each hold one of these (picked at map generation)
        public int[] StartAmounts;        // start_amounts = ...: the base fields, in order (each field gets the same set)

        /// <summary>What a scattered one holds, from its generation roll (0-999).</summary>
        public int AmountFor(int roll) =>
            Amounts != null && Amounts.Length > 0 ? Amounts[(roll < 0 ? 0 : roll > 999 ? 999 : roll) * Amounts.Length / 1000] : Amount;

        /// <summary>What the slot'th one of a base field holds.</summary>
        public int StartAmountFor(int slot) =>
            StartAmounts != null && StartAmounts.Length > 0 ? StartAmounts[(slot < 0 ? 0 : slot) % StartAmounts.Length] : StartAmount;

        /// <summary>Building-extracted sources with amount 0 never run out. (Salvage also has amount 0 in the data,
        /// but each pile gets its own amount when something is destroyed.)</summary>
        public bool Endless => Amount == 0 && !HarvestedByWorkers;
    }

    /// <summary>[map] section.</summary>
    public sealed class MapSettings
    {
        public int SandboxSize;
    }

    /// <summary>[combat] section.</summary>
    public sealed class CombatSettings
    {
        public Fix MinDamage;        // fraction of the bonus damage that always gets through armor
        public Fix CoverReduction;   // fraction removed when the target is in cover
        public Fix SalvageFraction;  // of scrap cost, left as a salvage pile on destruction
        public Fix IdleLeash;        // world units an idle unit will chase before returning
        public int PipeHp;
        public Fix AimTime;          // seconds a unit must stand still before it can shoot (Run and gun units don't)
        public Fix MovingAccuracy;   // share of shots that hit when fired on the move (Run and gun); 1 = no penalty
        public Fix RepairCost;       // fraction of a building's scrap cost that a full repair (empty to full) costs
    }

    /// <summary>Road numbers ([roads] section): laid by workers like pipes; ground units move faster on them.</summary>
    public sealed class RoadSettings
    {
        public ResourceCost CostPerTile;
        public Fix BuildTimePerTile;
        public Fix Speed;   // movement multiplier on a finished road tile
        public int Hp;
    }

    /// <summary>Wall numbers ([walls] section): laid by workers like pipes; a finished wall tile blocks ground units.</summary>
    public sealed class WallSettings
    {
        public ResourceCost CostPerTile;
        public Fix BuildTimePerTile;
        public int Hp;
        public Fix Armor;
    }

    /// <summary>Pipe numbers ([pipes] section).</summary>
    public sealed class PipeSettings
    {
        public ResourceCost CostPerTile;
        public Fix BuildTimePerTile;
    }

    /// <summary>
    /// An amount of each resource, indexed by ResourceType.Index. Used for costs.
    /// Parsed from text like "90 scrap, 25 gas".
    /// </summary>
    public sealed class ResourceCost
    {
        public readonly int[] Amounts;
        public ResourceCost(int resourceCount) { Amounts = new int[resourceCount]; }
        public int this[int index] => Amounts[index];
        public bool IsFree { get { foreach (int a in Amounts) if (a != 0) return false; return true; } }
    }

    /// <summary>A kind of unit, read from GameData.txt ([unit key] sections).</summary>
    public sealed class UnitArchetype
    {
        public int TypeId;          // position in the data file (1-based), used in commands and replays
        public string Key;          // e.g. "gun_truck"
        public string Name;
        public Fix Speed;           // world units per second
        public Fix Radius;          // world units
        public Fix AcquireRange;    // attack-move holds when an enemy is this close
        public ResourceCost Cost;
        public Fix TrainTime;       // seconds
        public bool IsWorker;
        public Fix BuildRate;       // workers: construction seconds per second of work
        public readonly List<SourceType> Harvests = new List<SourceType>(); // workers: what they can gather

        // Combat
        public Fix Hp;
        public Fix Armor;
        public string ArmorClass = "light";
        public Fix Vision;              // world units
        public Fix WeaponDamage;        // 0 = unarmed
        public Fix WeaponRange;
        public Fix WeaponCooldown;      // seconds
        public bool Flying;             // flies over ruins and buildings; sees and shoots over them
        public string Projectile = "";  // how its shots look (visual only): "" = tracer, "shell" = a visible shell in flight
        public bool Turret;             // turret = yes: only its turret turns to shoot; the hull keeps its heading
        public BuildingArchetype Requires; // requires = ...: can only be trained while you own a finished one of these
        public Fix HealRate;            // heal_rate: hp per second it mends one nearby friendly unit (mechanics), on the move
        public Fix HealRange;           // heal_range: how close that unit must be
        public string WeaponType = "kinetic"; // damage type, e.g. kinetic (bullets), explosive; resisted per type
        public List<string> UpgradedBy = new List<string>(); // upgraded_by = kinetic, fire: weapon upgrades it takes
                                                              // (empty = those for its own weapon type)
        public readonly Dictionary<string, Fix> BonusVs = new Dictionary<string, Fix>();
        public readonly Dictionary<string, Fix> Resist = new Dictionary<string, Fix>(); // damage type -> fraction blocked

        public bool HasWeapon => WeaponDamage > Fix.Zero;
        public bool CanHarvest(SourceType source) => Harvests.Contains(source);
        public Fix Bonus(string armorClass) => BonusVs.TryGetValue(armorClass, out var b) ? b : Fix.One;
    }

    /// <summary>A kind of building, read from GameData.txt ([building key] sections).</summary>
    /// <summary>
    /// [upgrade key]: something a unit can carry once it has received it (from a network with a building that
    /// grants it - see BuildingArchetype.Grants). Each unit keeps its own set; nothing is lost if the building goes.
    /// </summary>
    public sealed class UpgradeType
    {
        public int Index;                     // 0-based; the bit in SimUnit.Upgrades
        public string Key;
        public string Name;
        public string Description = "";
        public Fix SpeedMultiplier = Fix.One; // speed = 1.25: moves 25% faster
        public bool FireWhileMoving;          // fire_while_moving = yes: shoots what's in range while driving
        public bool Stackable;                // stackable = yes: each granting building on a network adds a level
        public string AppliesTo = "all";      // applies_to = kinetic / explosive / ...: only weapons of that type
        public Fix DamagePerLevel;            // damage = 0.15: +15% weapon damage per level
        public Fix RangePerLevel;             // range = 2: +2 world units (1 tile) of weapon range per level
        public Fix ResistPerLevel;            // resist = 0.08: takes 8% less damage per level (all damage types)

        /// <summary>Whether this upgrade's weapon bonuses apply to a unit of this type.</summary>
        public bool AppliesToWeapon(UnitArchetype t) =>
            AppliesTo == "all" || (t.HasWeapon && (t.UpgradedBy.Count > 0 ? t.UpgradedBy.Contains(AppliesTo) : t.WeaponType == AppliesTo));
    }

    /// <summary>
    /// [research key]: a one-off technology a player buys at a building that offers it (researches = ...). Once
    /// finished it counts for every building and unit that player has, for the rest of the match.
    /// </summary>
    public sealed class ResearchType
    {
        public int Index;                     // position among the [research] sections (0-based)
        public string Key;
        public string Name;
        public string Description = "";
        public ResourceCost Cost;
        public Fix Time;                      // seconds at full power
        public string Hotkey = "";
        public bool SteepRoads;               // steep_roads = yes: roads can be laid up hills (they make a way up)
    }

    public sealed class BuildingArchetype
    {
        public int TypeId;
        public string Key;
        public string Name;
        public int Width, Height;   // tiles
        public ResourceCost Cost;
        public Fix BuildTime;       // seconds for one worker
        public int PowerSupply;
        public int PowerDemand;
        public bool Buildable;
        public bool Gate;                 // gate = yes: its owner's units pass through it, everyone else's are blocked
        public string Hotkey = "";
        public string Category = "economy"; // build-menu tab: economy, defense or military
        public SourceType BuiltOn;        // must sit exactly on one of these (a refinery on a gas deposit)
        public ResourceType Produces;     // extractors: what they pipe into their network
        public Fix ProductionRate;        // per second, at full power
        public readonly List<ResourceType> DropOff = new List<ResourceType>();
        public Fix UnloadTime;            // drop-offs: seconds to unload at full power
        public Fix UnpoweredUnloadTime;   // ... with no power
        public readonly List<UnitArchetype> Trains = new List<UnitArchetype>();
        public BuildingArchetype Requires;  // must own a finished one of these before placing this
        public Fix UpgradeDamage;           // fraction added to all your units' weapon damage (0.15 = +15%)
        public Fix UpgradeRange;            // world units added to all your units' weapon range
        public readonly List<UpgradeType> Grants = new List<UpgradeType>(); // grants = ...: upgrades its network hands out to units
        public readonly List<ResearchType> Researches = new List<ResearchType>(); // researches = ...: technologies bought here

        public Fix Hp;
        public Fix Armor;
        public Fix Vision;
        public readonly Dictionary<string, Fix> Resist = new Dictionary<string, Fix>(); // damage type -> fraction blocked

        // Defensive buildings: a weapon, fired from the building's centre at the best enemy in range (needs power).
        public Fix WeaponDamage;        // 0 = unarmed
        public Fix WeaponRange;         // world units, from the centre
        public Fix WeaponCooldown;
        public string WeaponType = "kinetic";
        public string Projectile = "";
        public readonly Dictionary<string, Fix> BonusVs = new Dictionary<string, Fix>();
        public bool HasWeapon => WeaponDamage > Fix.Zero;
        public Fix Bonus(string armorClass) => BonusVs.TryGetValue(armorClass, out var b) ? b : Fix.One;

        // Repair buildings: hp per second to the most damaged of your units standing still within heal_range.
        public Fix HealRate;
        public Fix HealRange;

        public bool AcceptsDropOff(ResourceType r) => DropOff.Contains(r);
    }

    /// <summary>What each player starts with ([start] section).</summary>
    public sealed class StartSettings
    {
        public int Scavengers;
        public int ScoutBikes;
        public int GunTrucks;
        public int Windmills;
        public int Refineries;
        public int FieldWrecks;
        public int ExpansionDeposits;
        public int BaseSulfurSites;
        public int ExpansionSulfurSites;
        public int BaseRadioactiveSites;
        public int ExpansionRadioactiveSites;
    }

    /// <summary>
    /// Every gameplay number, parsed from Assets/Resources/Data/GameData.txt. The simulation never contains
    /// balance numbers itself. Resources, the map sources that yield them, and which workers can harvest which
    /// sources are all data, so a new resource or faction is new sections, not new code.
    /// Decimals are read with whole-number arithmetic only, so "5.5" becomes exactly the same fixed-point value
    /// on every machine. Hash is a fingerprint of the file that replays check against.
    /// </summary>
    public sealed class GameData
    {
        public readonly List<ResourceType> Resources = new List<ResourceType>();
        public readonly List<SourceType> Sources = new List<SourceType>();
        public readonly List<UnitArchetype> Units = new List<UnitArchetype>();
        public readonly List<BuildingArchetype> Buildings = new List<BuildingArchetype>();
        public readonly List<UpgradeType> Upgrades = new List<UpgradeType>();
        public readonly List<ResearchType> Research = new List<ResearchType>();
        public ResearchType FindResearch(string key) => Research.Find(r => r.Key == key);
        public readonly StartSettings Start = new StartSettings();
        public readonly PipeSettings Pipes = new PipeSettings();
        public readonly RoadSettings Roads = new RoadSettings();
        public readonly WallSettings Walls = new WallSettings();
        public readonly MapSettings Map = new MapSettings();
        public readonly CombatSettings Combat = new CombatSettings();
        public ulong Hash { get; private set; }

        public ResourceType Resource(string key) => Resources.Find(r => r.Key == key) ?? throw new KeyNotFoundException("No [resource " + key + "] in GameData.txt");
        public SourceType Source(string key) => Sources.Find(s => s.Key == key) ?? throw new KeyNotFoundException("No [source " + key + "] in GameData.txt");
        public UnitArchetype Unit(string key) => Units.Find(u => u.Key == key) ?? throw new KeyNotFoundException("No [unit " + key + "] in GameData.txt");
        public BuildingArchetype Building(string key) => Buildings.Find(b => b.Key == key) ?? throw new KeyNotFoundException("No [building " + key + "] in GameData.txt");
        public UnitArchetype UnitById(int id) => id >= 1 && id <= Units.Count ? Units[id - 1] : null;
        public BuildingArchetype BuildingById(int id) => id >= 1 && id <= Buildings.Count ? Buildings[id - 1] : null;
        public SourceType SourceById(int id) => id >= 1 && id <= Sources.Count ? Sources[id - 1] : null;

        /// <summary>The worker type players start with (the first unit with worker = yes).</summary>
        public UnitArchetype WorkerType => Units.Find(u => u.IsWorker);

        /// <summary>The building players start with (the first building that takes drop-offs).</summary>
        /// <summary>The Command HQ: the depository that trains workers (a scrap depot also takes drop-offs but isn't one).</summary>
        public BuildingArchetype HeadquartersType =>
            Buildings.Find(b => b.DropOff.Count > 0 && b.Trains.Exists(t => t.IsWorker)) ?? Buildings.Find(b => b.DropOff.Count > 0);

        // ---------- Parsing ----------

        /// <summary>Thrown with the file's line number, so a typo in the data says exactly where it is.</summary>
        public sealed class DataException : Exception
        {
            public DataException(int line, string message) : base("GameData.txt line " + line + ": " + message) { }
            public DataException(string message) : base("GameData.txt: " + message) { }
        }

        public static GameData Parse(string text)
        {
            var data = new GameData();
            var sections = ReadSections(text, out string[] lines);

            foreach (var s in sections.FindAll(x => x.Kind == "resource"))
            {
                var r = new ResourceType { Index = data.Resources.Count, Key = s.Key, Name = s.Text("name"), Start = s.Int("start") };
                if (s.Values.TryGetValue("color", out var c))
                {
                    var p = c.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 3 && TryParseFix(p[0], out var rr) && TryParseFix(p[1], out var gg) && TryParseFix(p[2], out var bb))
                    {
                        r.R = rr.ToFloat(); r.G = gg.ToFloat(); r.B = bb.ToFloat();
                    }
                    else throw new DataException(s.Lines["color"], s.Where + " 'color' should be three numbers like 0.8 0.6 0.4");
                }
                data.Resources.Add(r);
            }
            if (data.Resources.Count == 0) throw new DataException("there must be at least one [resource ...] section");

            foreach (var s in sections.FindAll(x => x.Kind == "source"))
            {
                var src = new SourceType
                {
                    TypeId = data.Sources.Count + 1,
                    Key = s.Key,
                    Name = s.Text("name"),
                    Amount = s.Int("amount")
                };
                string harvest = s.Text("harvest").ToLowerInvariant();
                if (harvest != "none") src.Resource = data.FindResource(s, s.Text("resource"), "resource");
                if (harvest == "workers")
                {
                    src.HarvestedByWorkers = true;
                    src.Carry = s.Int("carry");
                    src.GatherTime = s.Number("gather_time");
                    if (src.Carry <= 0 || src.GatherTime <= Fix.Zero || src.Amount < 0)
                        throw new DataException(s.Line, s.Where + " carry and gather_time must be above 0 (and amount not negative)");
                }
                else if (harvest == "building") src.ExtractorKey = s.Text("extractor");
                else if (harvest != "none") throw new DataException(s.Lines["harvest"], s.Where + " 'harvest' should be workers, building or none");
                if (s.Values.ContainsKey("size")) s.Size("size", out src.Width, out src.Height);
                src.Blocks = s.Flag("blocks", src.HarvestedByWorkers);
                src.PerTile = s.Flag("per_tile", false);
                src.StartAmount = s.Values.ContainsKey("start_amount") ? s.Int("start_amount") : src.Amount;
                src.BaseAmount = s.Values.ContainsKey("base_amount") ? s.Int("base_amount") : 0;
                src.Amounts = IntList(s, "amounts");
                src.StartAmounts = IntList(s, "start_amounts");
                data.Sources.Add(src);
            }

            foreach (var s in sections.FindAll(x => x.Kind == "unit"))
            {
                var u = new UnitArchetype
                {
                    TypeId = data.Units.Count + 1,
                    Key = s.Key,
                    Name = s.Text("name"),
                    Speed = s.Number("speed"),
                    Radius = s.Number("radius"),
                    AcquireRange = s.Number("acquire_range"),
                    Cost = data.ParseCost(s, "cost"),
                    TrainTime = s.Number("train_time"),
                    IsWorker = s.Flag("worker", false),
                    Flying = s.Flag("flying", false)
                };
                if (u.IsWorker)
                {
                    u.BuildRate = s.Number("build_rate");
                    foreach (var key in s.List("harvests"))
                    {
                        var src = data.Sources.Find(x => x.Key == key);
                        if (src == null) throw new DataException(s.Lines["harvests"], s.Where + " harvests '" + key + "', but there's no [source " + key + "]");
                        if (!src.HarvestedByWorkers) throw new DataException(s.Lines["harvests"], s.Where + " harvests '" + key + "', but that source is extracted by a building");
                        u.Harvests.Add(src);
                    }
                }
                if (s.Values.ContainsKey("heal_rate"))
                {
                    u.HealRate = s.Number("heal_rate");
                    u.HealRange = s.Number("heal_range");
                }
                u.Hp = s.Number("hp");
                u.Armor = s.Number("armor");
                u.ArmorClass = s.Text("armor_class").ToLowerInvariant();
                u.Vision = s.Number("vision");
                if (s.Values.ContainsKey("weapon_damage"))
                {
                    u.WeaponDamage = s.Number("weapon_damage");
                    u.WeaponRange = s.Number("weapon_range");
                    u.WeaponCooldown = s.Number("weapon_cooldown");
                    if (s.Values.ContainsKey("weapon_type")) u.WeaponType = s.Text("weapon_type").ToLowerInvariant();
                    if (s.Values.ContainsKey("upgraded_by")) foreach (var t in s.List("upgraded_by")) u.UpgradedBy.Add(t.ToLowerInvariant());
                    if (s.Values.ContainsKey("projectile")) u.Projectile = s.Text("projectile").ToLowerInvariant();
                    u.Turret = s.Flag("turret", false);
                    if (s.Values.ContainsKey("bonus_vs"))
                    {
                        foreach (var part in s.List("bonus_vs"))
                        {
                            var p = part.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            if (p.Length != 2 || !TryParseFix(p[1], out var mult))
                                throw new DataException(s.Lines["bonus_vs"], s.Where + " 'bonus_vs' should look like light 1.5, vehicle 0.6");
                            u.BonusVs[p[0].ToLowerInvariant()] = mult;
                        }
                    }
                    if (u.WeaponRange <= Fix.Zero || u.WeaponCooldown <= Fix.Zero)
                        throw new DataException(s.Line, s.Where + " weapon_range and weapon_cooldown must be above 0");
                }
                ParseResist(s, u.Resist);
                if (u.Hp <= Fix.Zero) throw new DataException(s.Line, s.Where + " hp must be above 0");
                if (u.Speed <= Fix.Zero || u.Radius <= Fix.Zero || u.Radius >= Fix.One)
                    throw new DataException(s.Line, s.Where + " needs speed above 0 and radius between 0 and 1 (units must fit in a tile)");
                data.Units.Add(u);
            }

            foreach (var s in sections.FindAll(x => x.Kind == "upgrade"))
            {
                var up = new UpgradeType { Index = data.Upgrades.Count, Key = s.Key, Name = s.Values.ContainsKey("name") ? s.Text("name") : s.Key };
                if (s.Values.ContainsKey("description")) up.Description = s.Text("description");
                if (s.Values.ContainsKey("speed")) up.SpeedMultiplier = s.Number("speed");
                up.FireWhileMoving = s.Flag("fire_while_moving", false);
                up.Stackable = s.Flag("stackable", false);
                if (s.Values.ContainsKey("applies_to")) up.AppliesTo = s.Text("applies_to").ToLowerInvariant();
                if (s.Values.ContainsKey("damage")) up.DamagePerLevel = s.Number("damage");
                if (s.Values.ContainsKey("range")) up.RangePerLevel = s.Number("range");
                if (s.Values.ContainsKey("resist")) up.ResistPerLevel = s.Number("resist");
                data.Upgrades.Add(up);
            }

            foreach (var s in sections.FindAll(x => x.Kind == "research"))
            {
                var r = new ResearchType
                {
                    Index = data.Research.Count, Key = s.Key, Name = s.Values.ContainsKey("name") ? s.Text("name") : s.Key,
                    Cost = data.ParseCost(s, "cost"), Time = s.Values.ContainsKey("time") ? s.Number("time") : Fix.FromInt(60)
                };
                if (s.Values.ContainsKey("description")) r.Description = s.Text("description");
                if (s.Values.ContainsKey("hotkey")) r.Hotkey = s.Text("hotkey").ToUpperInvariant();
                r.SteepRoads = s.Flag("steep_roads", false);
                if (r.Time <= Fix.Zero) throw new DataException(s.Line, s.Where + " time must be above 0");
                data.Research.Add(r);
            }

            foreach (var s in sections.FindAll(x => x.Kind == "building"))
            {
                var b = new BuildingArchetype
                {
                    TypeId = data.Buildings.Count + 1,
                    Key = s.Key,
                    Name = s.Text("name"),
                    Cost = data.ParseCost(s, "cost"),
                    BuildTime = s.Number("build_time"),
                    PowerSupply = s.Int("power_supply"),
                    PowerDemand = s.Int("power_demand"),
                    Buildable = s.Flag("buildable", true),
                    Gate = s.Flag("gate", false),
                    Hotkey = s.Values.TryGetValue("hotkey", out var hk) ? hk.ToUpperInvariant() : "",
                    Category = s.Values.TryGetValue("category", out var cat) ? cat.Trim().ToLowerInvariant() : "economy"
                };
                s.Size("size", out b.Width, out b.Height);
                b.Hp = s.Number("hp");
                b.Armor = s.Number("armor");
                b.Vision = s.Number("vision");
                ParseResist(s, b.Resist);
                if (s.Values.ContainsKey("weapon_damage"))
                {
                    b.WeaponDamage = s.Number("weapon_damage");
                    b.WeaponRange = s.Number("weapon_range");
                    b.WeaponCooldown = s.Number("weapon_cooldown");
                    if (s.Values.ContainsKey("weapon_type")) b.WeaponType = s.Text("weapon_type").ToLowerInvariant();
                    if (s.Values.ContainsKey("projectile")) b.Projectile = s.Text("projectile").ToLowerInvariant();
                    if (s.Values.ContainsKey("bonus_vs")) ParseBonus(s, b.BonusVs);
                    if (b.WeaponRange <= Fix.Zero || b.WeaponCooldown <= Fix.Zero)
                        throw new DataException(s.Line, s.Where + " weapon_range and weapon_cooldown must be above 0");
                }
                if (s.Values.ContainsKey("heal_rate"))
                {
                    b.HealRate = s.Number("heal_rate");
                    b.HealRange = s.Number("heal_range");
                }
                if (b.Hp <= Fix.Zero) throw new DataException(s.Line, s.Where + " hp must be above 0");
                if (s.Values.ContainsKey("built_on"))
                {
                    b.BuiltOn = data.Sources.Find(x => x.Key == s.Text("built_on"));
                    if (b.BuiltOn == null) throw new DataException(s.Lines["built_on"], s.Where + " built_on '" + s.Text("built_on") + "', but there's no such [source]");
                    if (b.BuiltOn.Width > b.Width || b.BuiltOn.Height > b.Height)
                        throw new DataException(s.Lines["built_on"], s.Where + " must be at least as big as the " + b.BuiltOn.Key + " it sits on");
                }
                if (s.Values.ContainsKey("produces"))
                {
                    var p = s.Text("produces").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length != 2 || !TryParseFix(p[0], out b.ProductionRate))
                        throw new DataException(s.Lines["produces"], s.Where + " 'produces' should look like 1.25 gas");
                    b.Produces = data.FindResource(s, p[1], "produces");
                }
                if (s.Values.ContainsKey("drop_off"))
                {
                    foreach (var key in s.List("drop_off")) b.DropOff.Add(data.FindResource(s, key, "drop_off"));
                    b.UnloadTime = s.Number("unload_time");
                    b.UnpoweredUnloadTime = s.Number("unpowered_unload_time");
                }
                if (s.Values.ContainsKey("upgrade"))
                {
                    var p = s.Text("upgrade").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length != 2 || !TryParseFix(p[1], out var amount) || (p[0] != "damage" && p[0] != "range"))
                        throw new DataException(s.Lines["upgrade"], s.Where + " 'upgrade' should look like damage 0.15 or range 2");
                    if (p[0] == "damage") b.UpgradeDamage = amount; else b.UpgradeRange = amount;
                }
                if (s.Values.ContainsKey("grants"))
                    foreach (var key in s.List("grants"))
                    {
                        var up = data.Upgrades.Find(x => x.Key == key);
                        if (up == null) throw new DataException(s.Lines["grants"], s.Where + " grants '" + key + "', but there's no [upgrade " + key + "]");
                        b.Grants.Add(up);
                    }
                if (s.Values.ContainsKey("researches"))
                    foreach (var key in s.List("researches"))
                    {
                        var r = data.FindResearch(key);
                        if (r == null) throw new DataException(s.Lines["researches"], s.Where + " researches '" + key + "', but there's no [research " + key + "]");
                        b.Researches.Add(r);
                    }
                if (s.Values.ContainsKey("trains"))
                {
                    foreach (var key in s.List("trains"))
                    {
                        var unit = data.Units.Find(u => u.Key == key);
                        if (unit == null) throw new DataException(s.Lines["trains"], s.Where + " trains '" + key + "', but there's no [unit " + key + "]");
                        b.Trains.Add(unit);
                    }
                }
                data.Buildings.Add(b);
            }

            // requires = ... can name any building, so it's resolved once they're all read.
            foreach (var s in sections.FindAll(x => x.Kind == "building"))
            {
                if (!s.Values.ContainsKey("requires")) continue;
                var b = data.Buildings.Find(x => x.Key == s.Key);
                b.Requires = data.Buildings.Find(x => x.Key == s.Text("requires"));
                if (b.Requires == null || b.Requires == b)
                    throw new DataException(s.Lines["requires"], s.Where + " requires '" + s.Text("requires") + "', but there's no other [building " + s.Text("requires") + "]");
            }

            // A unit's requires = ... names a building, so it's resolved once those are read too.
            foreach (var s in sections.FindAll(x => x.Kind == "unit"))
            {
                if (!s.Values.ContainsKey("requires")) continue;
                var u = data.Units.Find(x => x.Key == s.Key);
                u.Requires = data.Buildings.Find(x => x.Key == s.Text("requires"));
                if (u.Requires == null)
                    throw new DataException(s.Lines["requires"], s.Where + " requires '" + s.Text("requires") + "', but there's no [building " + s.Text("requires") + "]");
            }

            Section start = sections.Find(s => s.Kind == "start") ?? throw new DataException("missing [start] section");
            data.Start.Scavengers = start.Int("scavengers");
            data.Start.ScoutBikes = start.Int("scout_bikes");
            data.Start.GunTrucks = start.Int("gun_trucks");
            data.Start.Windmills = start.Int("windmills");
            data.Start.Refineries = start.Int("refineries");
            data.Start.FieldWrecks = start.Int("field_wrecks");
            data.Start.ExpansionDeposits = start.Int("expansion_deposits");
            data.Start.BaseSulfurSites = start.Values.ContainsKey("base_sulfur_sites") ? start.Int("base_sulfur_sites") : 0;
            data.Start.ExpansionSulfurSites = start.Values.ContainsKey("expansion_sulfur_sites") ? start.Int("expansion_sulfur_sites") : 0;
            data.Start.BaseRadioactiveSites = start.Values.ContainsKey("base_radioactive_sites") ? start.Int("base_radioactive_sites") : 0;
            data.Start.ExpansionRadioactiveSites = start.Values.ContainsKey("expansion_radioactive_sites") ? start.Int("expansion_radioactive_sites") : 0;

            Section map = sections.Find(s => s.Kind == "map") ?? throw new DataException("missing [map] section");
            data.Map.SandboxSize = map.Int("sandbox_size");
            if (data.Map.SandboxSize < 64 || data.Map.SandboxSize > 256) throw new DataException(map.Lines["sandbox_size"], "[map] sandbox_size must be between 64 and 256");

            Section combat = sections.Find(s => s.Kind == "combat") ?? throw new DataException("missing [combat] section");
            data.Combat.MinDamage = combat.Number("min_damage");
            data.Combat.CoverReduction = combat.Number("cover_reduction");
            data.Combat.SalvageFraction = combat.Number("salvage_fraction");
            data.Combat.IdleLeash = combat.Number("idle_leash");
            data.Combat.PipeHp = combat.Int("pipe_hp");
            data.Combat.RepairCost = combat.Values.ContainsKey("repair_cost") ? combat.Number("repair_cost") : Fix.Half;
            data.Combat.AimTime = combat.Values.ContainsKey("aim_time") ? combat.Number("aim_time") : Fix.Ratio(2, 5);
            data.Combat.MovingAccuracy = combat.Values.ContainsKey("moving_accuracy") ? combat.Number("moving_accuracy") : Fix.One;

            Section pipes = sections.Find(s => s.Kind == "pipes") ?? throw new DataException("missing [pipes] section");
            data.Pipes.CostPerTile = data.ParseCost(pipes, "cost_per_tile");
            data.Pipes.BuildTimePerTile = pipes.Number("build_time_per_tile");

            // Roads and walls (optional sections; sensible defaults if a data file predates them).
            Section roads = sections.Find(s => s.Kind == "roads");
            data.Roads.CostPerTile = roads != null && roads.Values.ContainsKey("cost_per_tile") ? data.ParseCost(roads, "cost_per_tile") : new ResourceCost(data.Resources.Count);
            data.Roads.BuildTimePerTile = roads != null && roads.Values.ContainsKey("build_time_per_tile") ? roads.Number("build_time_per_tile") : Fix.One;
            data.Roads.Speed = roads != null && roads.Values.ContainsKey("speed") ? roads.Number("speed") : Fix.Ratio(13, 10);
            data.Roads.Hp = roads != null && roads.Values.ContainsKey("hp") ? roads.Int("hp") : 80;
            Section walls = sections.Find(s => s.Kind == "walls");
            data.Walls.CostPerTile = walls != null && walls.Values.ContainsKey("cost_per_tile") ? data.ParseCost(walls, "cost_per_tile") : new ResourceCost(data.Resources.Count);
            data.Walls.BuildTimePerTile = walls != null && walls.Values.ContainsKey("build_time_per_tile") ? walls.Number("build_time_per_tile") : Fix.FromInt(3);
            data.Walls.Hp = walls != null && walls.Values.ContainsKey("hp") ? walls.Int("hp") : 300;
            data.Walls.Armor = walls != null && walls.Values.ContainsKey("armor") ? walls.Number("armor") : Fix.FromInt(3);

            foreach (var src in data.Sources)
            {
                if (src.HarvestedByWorkers || src.Resource == null) continue;
                var ex = data.Buildings.Find(b => b.Key == src.ExtractorKey);
                if (ex == null || ex.BuiltOn != src)
                    throw new DataException("[source " + src.Key + "] extractor '" + src.ExtractorKey + "' needs a [building " + src.ExtractorKey + "] with built_on = " + src.Key);
            }

            if (data.WorkerType == null) throw new DataException("no unit has 'worker = yes'");
            if (data.HeadquartersType == null) throw new DataException("no building has a 'drop_off' list");
            data.Source("wreck");
            data.Source("gas_deposit");
            data.Source("salvage");
            data.Building("windmill");
            data.Unit("scout_bike");
            data.Unit("gun_truck");

            data.Hash = Fingerprint(lines);
            return data;
        }

        /// <summary>An optional list of whole numbers ("60 100 150" or "60, 100, 150"); null when absent.</summary>
        static int[] IntList(Section s, string name)
        {
            if (!s.Values.TryGetValue(name, out var v)) return null;
            var parts = v.Replace(",", " ").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out result[i]) || result[i] < 0)
                    throw new DataException(s.Lines[name], s.Where + " '" + name + "' should be whole numbers, like 60 100 150");
            return result;
        }

        static void ParseBonus(Section s, Dictionary<string, Fix> into)
        {
            foreach (var part in s.List("bonus_vs"))
            {
                var p = part.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 2 || !TryParseFix(p[1], out var mult))
                    throw new DataException(s.Lines["bonus_vs"], s.Where + " 'bonus_vs' should look like light 1.5, vehicle 0.6");
                into[p[0].ToLowerInvariant()] = mult;
            }
        }

        /// <summary>"resist = kinetic 0.33, fire 0.5": the fraction of each damage type that's blocked (0 to 1).</summary>
        static void ParseResist(Section s, Dictionary<string, Fix> into)
        {
            if (!s.Values.ContainsKey("resist")) return;
            foreach (var part in s.List("resist"))
            {
                var p = part.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 2 || !TryParseFix(p[1], out var f) || f < Fix.Zero || f > Fix.One)
                    throw new DataException(s.Lines["resist"], s.Where + " 'resist' should look like kinetic 0.33 (a fraction from 0 to 1)");
                into[p[0].ToLowerInvariant()] = f;
            }
        }

        ResourceType FindResource(Section s, string key, string field)
        {
            var r = Resources.Find(x => x.Key == key.Trim());
            if (r == null) throw new DataException(s.Lines[field], s.Where + " names resource '" + key.Trim() + "', but there's no [resource " + key.Trim() + "]");
            return r;
        }

        /// <summary>"90 scrap, 25 gas" -> amounts per resource. "0" or "free" means nothing.</summary>
        ResourceCost ParseCost(Section s, string field)
        {
            var cost = new ResourceCost(Resources.Count);
            string text = s.Text(field).Trim();
            if (text == "0" || text.ToLowerInvariant() == "free") return cost;
            foreach (var part in text.Split(','))
            {
                var p = part.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 2 || !int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount) || amount < 0)
                    throw new DataException(s.Lines[field], s.Where + " '" + field + "' should look like 90 scrap, 25 gas");
                cost.Amounts[FindResource(s, p[1], field).Index] += amount;
            }
            return cost;
        }

        static List<Section> ReadSections(string text, out string[] lines)
        {
            var sections = new List<Section>();
            Section current = null;
            lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0) continue;

                if (line.StartsWith("["))
                {
                    if (!line.EndsWith("]")) throw new DataException(i + 1, "section header must end with ]");
                    string[] head = line.Substring(1, line.Length - 2).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (head.Length == 0) throw new DataException(i + 1, "empty section header");
                    current = new Section { Kind = head[0], Key = head.Length > 1 ? head[1] : "", Line = i + 1 };
                    sections.Add(current);
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq < 0) throw new DataException(i + 1, "expected 'name = value'");
                if (current == null) throw new DataException(i + 1, "value outside any [section]");
                string name = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                if (current.Values.ContainsKey(name)) throw new DataException(i + 1, "'" + name + "' appears twice in " + current.Where);
                current.Values[name] = value;
                current.Lines[name] = i + 1;
            }
            return sections;
        }

        static string StripComment(string line)
        {
            int hash = line.IndexOf('#');
            return hash >= 0 ? line.Substring(0, hash) : line;
        }

        /// <summary>FNV-1a over the meaningful text (comments and spacing don't count).</summary>
        static ulong Fingerprint(string[] lines)
        {
            ulong h = 14695981039346656037UL;
            foreach (var raw in lines)
            {
                string line = StripComment(raw).Replace(" ", "").Replace("\t", "");
                foreach (char c in line)
                {
                    h ^= c;
                    h *= 1099511628211UL;
                }
                h ^= '\n';
                h *= 1099511628211UL;
            }
            return h;
        }

        sealed class Section
        {
            public string Kind, Key;
            public int Line;
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            public readonly Dictionary<string, int> Lines = new Dictionary<string, int>();

            public string Where => "[" + Kind + (Key.Length > 0 ? " " + Key : "") + "]";

            string Raw(string name)
            {
                if (!Values.TryGetValue(name, out var v)) throw new DataException(Line, Where + " is missing '" + name + "'");
                return v;
            }

            public string Text(string name) => Raw(name);

            public List<string> List(string name)
            {
                var result = new List<string>();
                foreach (var p in Raw(name).Split(',')) if (p.Trim().Length > 0) result.Add(p.Trim());
                return result;
            }

            public int Int(string name)
            {
                string v = Raw(name);
                if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
                    throw new DataException(Lines[name], Where + " '" + name + "' should be a whole number, not '" + v + "'");
                return result;
            }

            public bool Flag(string name, bool fallback)
            {
                if (!Values.TryGetValue(name, out var v)) return fallback;
                v = v.ToLowerInvariant();
                if (v == "yes" || v == "true") return true;
                if (v == "no" || v == "false") return false;
                throw new DataException(Lines[name], Where + " '" + name + "' should be yes or no, not '" + v + "'");
            }

            public void Size(string name, out int w, out int h)
            {
                string v = Raw(name).Replace(" ", "").ToLowerInvariant();
                string[] p = v.Split('x');
                if (p.Length != 2 || !int.TryParse(p[0], out w) || !int.TryParse(p[1], out h) || w < 1 || h < 1)
                    throw new DataException(Lines[name], Where + " '" + name + "' should look like 4 x 3");
            }

            /// <summary>Reads "5", "5.5" or "-0.25" exactly, without floating point.</summary>
            public Fix Number(string name)
            {
                string v = Raw(name);
                if (!TryParseFix(v, out var f))
                    throw new DataException(Lines[name], Where + " '" + name + "' should be a number, not '" + v + "'");
                return f;
            }
        }

        public static bool TryParseFix(string text, out Fix value)
        {
            value = Fix.Zero;
            text = text.Trim();
            if (text.Length == 0) return false;
            bool negative = text[0] == '-';
            if (negative) text = text.Substring(1);
            int dot = text.IndexOf('.');
            string whole = dot < 0 ? text : text.Substring(0, dot);
            string frac = dot < 0 ? "" : text.Substring(dot + 1);
            if (whole.Length == 0) whole = "0";
            if (frac.Length > 6) frac = frac.Substring(0, 6);
            if (!long.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out long w)) return false;
            long f = 0, scale = 1;
            if (frac.Length > 0 && !long.TryParse(frac, NumberStyles.None, CultureInfo.InvariantCulture, out f)) return false;
            for (int i = 0; i < frac.Length; i++) scale *= 10;
            long raw = (w << Fix.Shift) + (f << Fix.Shift) / scale;
            value = Fix.FromRaw(negative ? -raw : raw);
            return true;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(Resources.Count).Append(" resources, ").Append(Sources.Count).Append(" sources, ")
              .Append(Units.Count).Append(" units, ").Append(Buildings.Count).Append(" buildings, fingerprint ").Append(Hash.ToString("X16"));
            return sb.ToString();
        }
    }
}
