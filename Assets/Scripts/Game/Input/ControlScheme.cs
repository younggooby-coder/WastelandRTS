using UnityEngine;
using UnityEngine.InputSystem;

namespace Wasteland
{
    /// <summary>
    /// Keyboard layouts. Switch in the debug panel; the choice is saved between sessions.
    ///
    /// WASD (default): W A S D pan the camera (arrows still work), Q attack-move, E hold position, X stop, R repair.
    ///   No building hotkeys: build from a scavenger's panel. Production buildings train with Z X C V B.
    /// Classic: arrows pan, A attack-move, S stop, H hold position, building hotkeys from the data file
    ///   (D, W, R, G), production buildings train with Q W E R T.
    ///
    /// Shared by both: F attack (with combat units selected; anything, even your own) or else idle worker, P pipe, O road, L wall, Space/Home jump home, [ ] rotate, 1-9 control groups, Tab switch player.
    /// </summary>
    public static class ControlScheme
    {
        public enum Layout { Wasd = 0, Classic = 1 }

        const string PrefKey = "Wasteland.ControlScheme";
        static bool loaded;
        static Layout current = Layout.Wasd;

        public static Layout Current
        {
            get
            {
                if (!loaded)
                {
                    loaded = true;
                    current = (Layout)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, (int)Layout.Wasd), 0, 1);
                }
                return current;
            }
            set
            {
                loaded = true;
                current = value;
                PlayerPrefs.SetInt(PrefKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static bool Wasd => Current == Layout.Wasd;
        public static string Name => Wasd ? "WASD" : "Classic";

        public static Key AttackMove => Wasd ? Key.Q : Key.A;
        public static Key Stop => Wasd ? Key.X : Key.S;
        public static Key Hold => Wasd ? Key.E : Key.H;
        /// <summary>Scavengers: then click one of your buildings to repair it (Classic uses E, since R is the refinery).</summary>
        public static Key Repair => Wasd ? Key.R : Key.E;

        /// <summary>Building placement hotkeys from the data file (Classic only).</summary>
        public static bool BuildingHotkeys => !Wasd;

        /// <summary>Keys for a production building's train buttons, first slot first.</summary>
        public static Key[] TrainKeys => Wasd ? WasdTrain : ClassicTrain;
        static readonly Key[] WasdTrain = { Key.Z, Key.X, Key.C, Key.V, Key.B };
        static readonly Key[] ClassicTrain = { Key.Q, Key.W, Key.E, Key.R, Key.T };

        /// <summary>Button label for a key, e.g. "[Q] ".</summary>
        public static string Tag(Key key) => "[" + key.ToString().ToUpperInvariant() + "] ";

        public static string HelpLine => Wasd
            ? "WASD/arrows/edge pan · Q attack-move · F attack · E hold · X stop · R repair · F idle worker · P pipe · O road · L wall · Z-B train · C cancel site"
            : "Arrows/edge pan · A attack-move · F attack · H hold · S stop · E repair · F idle worker · P pipe · O road · L wall · D W R G build · Q-T train · C cancel site";
    }
}
