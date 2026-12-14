using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// Where a tower built from <see cref="RedTowerLayout"/> (local coordinates, lower footprint
    /// 0..40) stands in the world. The local centre (20, y, 20) goes to <see cref="Center"/> and the
    /// tower is turned by <see cref="Yaw"/> (0 or 180 degrees, so every piece stays on the 1 x 0.5 x 1
    /// destruction grid). The main facade (entrance, front balcony) is the local z = 0 side.
    ///
    /// Red: centre (0, 0, 0), yaw 0   -> main facade at world z = -20, facing -Z.
    /// Blue: centre (0, 0, -90), yaw 180 -> main facade at world z = -70, facing +Z.
    /// The two main facades face each other 50 units apart.
    /// </summary>
    public sealed class TowerPlacement
    {
        public Team Team { get; private set; }
        public string Prefix { get; private set; }   // "Red" / "Blue": Red_Island, Blue_Tower, ...
        public Vector3 Center { get; private set; }
        public float Yaw { get; private set; }
        /// <summary>Layout of the tower placed here (Specs.Original for the original towers).</summary>
        public RedTowerLayout.Spec Spec { get; private set; } = RedTowerLayout.Specs.Original;
        /// <summary>Local x of the tower axis (20 for the original tower, 16 for the definitive one).</summary>
        public float LocalCenterX => Spec.CenterX;

        public static readonly TowerPlacement Red = new() { Team = Team.Red, Prefix = "Red", Center = Vector3.zero, Yaw = 0f };
        public static readonly TowerPlacement Blue = new() { Team = Team.Blue, Prefix = "Blue", Center = new Vector3(0f, 0f, -90f), Yaw = 180f };

        public static TowerPlacement For(Team team) => team == Team.Blue ? Blue : Red;

        /// <summary>
        /// TwinTowers_Definitivo: the narrower towers on the world x = 0 axis, 100 units of free space
        /// between the facing floor-5/6 facades (red z -23, blue z -123; lower facades 106 apart).
        /// </summary>
        public static readonly TowerPlacement RedDefinitive = new() { Team = Team.Red, Prefix = "Red", Center = Vector3.zero, Yaw = 0f, Spec = RedTowerLayout.Specs.Definitive };
        public static readonly TowerPlacement BlueDefinitive = new() { Team = Team.Blue, Prefix = "Blue", Center = new Vector3(0f, 0f, DefinitiveBlueZ), Yaw = 180f, Spec = RedTowerLayout.Specs.Definitive };
        /// <summary>Blue tower centre z in TwinTowers_Definitivo: upper facades at -23 and -23 - 100.</summary>
        public const float DefinitiveBlueZ = -146f;

        /// <summary>Local tower coordinates -> world.</summary>
        public Vector3 ToWorld(Vector3 local)
        {
            float cx = Spec.CenterX;   // 20 (original) -> exactly as before
            if (Yaw == 0f) return local + new Vector3(Center.x - cx, Center.y, Center.z - 20f);   // red: exactly local + (-20, 0, -20)
            return new Vector3(Center.x - (local.x - cx), Center.y + local.y, Center.z - (local.z - 20f));
        }

        public Quaternion Rotation(float localYaw) => Quaternion.Euler(0f, localYaw + Yaw, 0f);

        /// <summary>World z of the main facade (outer face of the lower front wall).</summary>
        public float MainFacadeZ => ToWorld(new Vector3(20f, 0f, RedTowerLayout.LowerMin)).z;
    }
}
