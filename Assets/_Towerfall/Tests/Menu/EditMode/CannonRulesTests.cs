using System.Linq;
using NUnit.Framework;
using Towerfall.Gameplay;
using Towerfall.Netcode;
using UnityEditor;
using UnityEngine;

namespace Towerfall.Tests.Menu
{
    /// <summary>Launch cannons (2026-12-12): approved layout, limits, ballistics, rules and the prefab.</summary>
    public class CannonRulesTests
    {
        static Vector3 Mirror(Vector3 p) => new(-p.x, p.y, -146f - p.z);

        [Test]
        public void EightCannons_ApprovedSpots_FourPerTeam_ExactMirror()
        {
            var s = CannonRules.Spots;
            Assert.AreEqual(8, s.Length);
            var red = new[] { new Vector3(-8f, 29.5f, -18f), new Vector3(8f, 29.5f, -18f), new Vector3(-8f, 29.5f, 18f), new Vector3(8f, 29.5f, 18f) };
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(Team.Red, s[i].Team); Assert.AreEqual(Team.Blue, s[i + 4].Team);
                Assert.AreEqual(red[i], s[i].Feet, $"red {i}");
                Assert.AreEqual(Mirror(red[i]), s[i + 4].Feet, $"blue {i} = mirror of red {i}");
                Assert.AreEqual(180f, s[i].RestYaw); Assert.AreEqual(0f, s[i + 4].RestYaw);
                Assert.AreEqual(s[i].Front, s[i + 4].Front);
                Assert.AreEqual(Mirror(s[i].Exit), s[i + 4].Exit, "exit points mirrored too");
                // exits stay on the terrace, between the cannon and the pyramid (|x| <= 16, 12.5 < |z| < 21.5 from the tower centre)
                Assert.LessOrEqual(Mathf.Abs(s[i].Exit.x), 16f); float zr = Mathf.Abs(s[i].Exit.z);
                Assert.Greater(zr, 12.5f); Assert.Less(zr, 21.5f);
            }
            Assert.AreEqual(2, s.Count(x => x.Team == Team.Red && x.Front)); Assert.AreEqual(2, s.Count(x => x.Team == Team.Red && !x.Front));
            Assert.AreEqual(2, s.Count(x => x.Team == Team.Blue && x.Front)); Assert.AreEqual(2, s.Count(x => x.Team == Team.Blue && !x.Front));
            for (int i = 0; i < 8; i++) for (int j = i + 1; j < 8; j++)
                Assert.GreaterOrEqual(Vector2.Distance(new Vector2(s[i].Feet.x, s[i].Feet.z), new Vector2(s[j].Feet.x, s[j].Feet.z)), 16f, $"{i}-{j} far apart (swing circles never touch)");
        }

        [Test]
        public void Limits_Speed25To65_Elevation5To85_Reload5_Support3Of6()
        {
            Assert.AreEqual(25f, CannonRules.Speed(0f), 1e-4f); Assert.AreEqual(65f, CannonRules.Speed(1f), 1e-4f);
            Assert.AreEqual(25f, CannonRules.Speed(-3f), 1e-4f); Assert.AreEqual(65f, CannonRules.Speed(7f), 1e-4f);
            Assert.AreEqual(5f, CannonRules.ClampElevation(-20f)); Assert.AreEqual(85f, CannonRules.ClampElevation(120f)); Assert.AreEqual(40f, CannonRules.ClampElevation(40f));
            Assert.AreEqual(5f, CannonRules.Cooldown);
            Assert.IsTrue(CannonRules.SupportValid(6)); Assert.IsTrue(CannonRules.SupportValid(3)); Assert.IsFalse(CannonRules.SupportValid(2)); Assert.IsFalse(CannonRules.SupportValid(0));
            // 2026-12-12: support anywhere (the cannon can fall to another floor)
            Assert.IsTrue(CannonRules.SupportValid(3, 6)); Assert.IsFalse(CannonRules.SupportValid(2, 6));
            Assert.IsTrue(CannonRules.SupportValid(0, 0), "indestructible ground: always");
            Assert.IsTrue(CannonRules.SupportValid(2, 4)); Assert.IsFalse(CannonRules.SupportValid(1, 4)); Assert.IsTrue(CannonRules.SupportValid(1, 1)); Assert.IsFalse(CannonRules.SupportValid(0, 2));
            Assert.AreEqual(1f, CannonRules.SlabHeight);
            Assert.AreEqual(CannonRules.SlabHeight + CannonRules.PivotHeight, CannonRules.Pivot(Vector3.zero).y, 1e-4f, "the barrel is 1 m higher");
            Assert.AreEqual(Mathf.Sqrt(2f * 20f / 20f), CannonRules.FallSeconds(20f), 1e-4f);
        }

        [Test]
        public void Ballistics_DirectionPositionRange_PreviewFormulaIsTheFlightFormula()
        {
            var d = CannonRules.Direction(180f, 45f);
            Assert.AreEqual(0f, d.x, 1e-4f); Assert.AreEqual(0.7071f, d.y, 1e-3f); Assert.AreEqual(-0.7071f, d.z, 1e-3f);
            Vector3 start = new(0f, 32f, -20f), v = CannonRules.Velocity(180f, 45f, 1f);
            Assert.AreEqual(65f, v.magnitude, 1e-3f);
            for (float t = 0f; t <= 4f; t += 0.5f)
            {
                Vector3 p = CannonRules.Position(start, v, 20f, t);
                Assert.AreEqual(start.x + v.x * t, p.x, 1e-3f); Assert.AreEqual(start.z + v.z * t, p.z, 1e-3f);
                Assert.AreEqual(start.y + v.y * t - 10f * t * t, p.y, 1e-3f);
                Assert.AreEqual(v.y - 20f * t, CannonRules.VelocityAt(v, 20f, t).y, 1e-3f);
            }
            Assert.AreEqual(65f * 65f / 20f, CannonRules.FlatRange(45f, 1f, 20f), 0.5f, "max range 211 m");
            Assert.Greater(CannonRules.FlatRange(45f, 1f, 20f), 149f, "the back cannons reach the enemy tower");
            Assert.Less(CannonRules.FlatRange(45f, 0f, 20f), 113f, "low power stays short of the enemy");
            // the launch starts beyond the muzzle, in the aim direction, above the roof
            var f = CannonRules.Spots[0].Feet;
            Vector3 c = CannonRules.LaunchCentre(f, 180f, 5f), m = CannonRules.Muzzle(f, 180f, 5f);
            Assert.AreEqual(CannonRules.LaunchClearance, Vector3.Distance(c, m), 1e-3f);
            Assert.Greater(c.y - f.y, 1f); Assert.Less(c.z, f.z - CannonRules.BarrelLength);
        }

        [Test]
        public void Rules_OwnTeamOnly_OneOccupant_Range_Alive_Running_Cooldown()
        {
            Assert.IsNull(CannonRules.EnterBlocker(0, Team.Red, true, true, false, false, false, 1f, 3f));
            StringAssert.Contains("enemigo", CannonRules.EnterBlocker(4, Team.Red, true, true, false, false, false, 1f, 3f));
            StringAssert.Contains("enemigo", CannonRules.EnterBlocker(0, Team.Blue, true, true, false, false, false, 1f, 3f));
            StringAssert.Contains("ocupado", CannonRules.EnterBlocker(0, Team.Red, true, true, false, true, false, 1f, 3f));
            StringAssert.Contains("inutilizado", CannonRules.EnterBlocker(0, Team.Red, true, true, true, false, false, 1f, 3f));
            StringAssert.Contains("lejos", CannonRules.EnterBlocker(0, Team.Red, true, true, false, false, false, 5f, 3f));
            StringAssert.Contains("eliminado", CannonRules.EnterBlocker(0, Team.Red, false, true, false, false, false, 1f, 3f));
            StringAssert.Contains("partida", CannonRules.EnterBlocker(0, Team.Red, true, false, false, false, false, 1f, 3f));
            StringAssert.Contains("Ya estas", CannonRules.EnterBlocker(1, Team.Red, true, true, false, false, true, 1f, 3f));
            Assert.IsNotNull(CannonRules.EnterBlocker(8, Team.Red, true, true, false, false, false, 1f, 3f));
            Assert.IsNull(CannonRules.FireBlocker(true, true, true, false, 10, 9.9));
            StringAssert.Contains("recargando", CannonRules.FireBlocker(true, true, true, false, 10, 12));
            StringAssert.Contains("No estas", CannonRules.FireBlocker(false, true, true, false, 10, 0));
            StringAssert.Contains("inutilizado", CannonRules.FireBlocker(true, true, true, true, 10, 0));
        }

        [Test]
        public void Hud_CannonPanel_And_Prompt_NeverCoverHealthSlotsOrNotification()
        {
            foreach (var res in new[] { new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(1024, 768) })
            {
                float sc = Towerfall.NetGame.NetMatchHud.ScaleFor(res.x, res.y), w = res.x / sc, h = res.y / sc;
                var panel = Towerfall.NetGame.CannonHud.PanelRect(w, h); var prompt = Towerfall.NetGame.CannonHud.PromptRect(w, h);
                string at = $"{res.x}x{res.y}";
                Assert.IsTrue(panel.xMin >= 0f && panel.xMax <= w && panel.yMax <= h, at + ": panel on screen");
                Assert.IsFalse(panel.Overlaps(Towerfall.NetGame.MatchOverlay.HealthRect(w, h)), at + ": health bar");
                for (int i = 0; i < Towerfall.NetGame.MatchOverlay.Slots; i++) Assert.IsFalse(panel.Overlaps(Towerfall.NetGame.MatchOverlay.SlotRect(w, h, i)), at + ": slot " + i);
                Assert.IsFalse(prompt.Overlaps(Towerfall.NetGame.MatchOverlay.HealthRect(w, h)) || prompt.Overlaps(Towerfall.NetGame.NetMatchHud.NotificationRect(w, h)), at + ": prompt");
            }
        }

        [Test]
        public void Prefab_Light_NoRigidbody_SlabsAndBodyColliders_WiredInTheNetworkPrefabs()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Towerfall/Prefabs/Cannon/PF_Cannon.prefab");
            Assert.IsNotNull(prefab);
            Assert.AreEqual(0, prefab.GetComponentsInChildren<Rigidbody>(true).Length, "no physics body");
            Assert.AreEqual(2, prefab.GetComponentsInChildren<Collider>(true).Length, "body + slabs (2026-12-12)");
            Assert.AreEqual(6, prefab.GetComponentsInChildren<Renderer>(true).Length, "5 renderers + the slabs");
            var slabs = prefab.transform.Find("Slabs"); Assert.IsNotNull(slabs, "slabs under the cannon");
            Assert.AreEqual(CannonRules.SlabHeight, slabs.GetComponent<Renderer>().bounds.size.y, 0.05f, "1 m of slabs");
            Assert.AreEqual(CannonRules.SlabHeight, prefab.transform.Find("Mount").localPosition.y, 1e-3f, "the cannon stands on them");
            int tris = prefab.GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh.triangles.Length / 3);
            Assert.Less(tris, 4000, "light mesh");
            Assert.LessOrEqual(prefab.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Distinct().Count(), 4, "4 shared materials (stone slabs)");
            Assert.IsNotNull(prefab.GetComponent<CannonView>());
            var match = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Towerfall/Prefabs/Net/PF_NetMatch.prefab");
            var sys = match.GetComponent<NetCannonSystem>();
            Assert.IsNotNull(sys, "NetCannonSystem on PF_NetMatch");
            Assert.AreSame(prefab, new SerializedObject(sys).FindProperty("viewPrefab").objectReferenceValue);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Scratch/Multiplayer/Net/PF_NetPlayer.prefab").GetComponent<NetCannonUser>(), "NetCannonUser on PF_NetPlayer");
        }
    }
}
