using NUnit.Framework;
using Towerfall.Weapons;
using UnityEditor;

namespace Towerfall.Tests
{
    /// <summary>The three weapon definitions kept as reusable data (id, prefab, stored hold pose).</summary>
    public class WeaponDefinitionTests
    {
        [TestCase("Bazooka", 1, false)]
        [TestCase("Pistol", 2, false)]
        [TestCase("Sword", 3, true)]
        public void Definition_HasIdPrefabAndHoldPose(string id, int pose, bool movingOnly)
        {
            var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"Assets/_Towerfall/Data/Weapons/WD_{id}.asset");
            Assert.IsNotNull(def, $"WD_{id}.asset");
            Assert.AreEqual(id, def.Id);
            Assert.IsNotNull(def.Prefab, "prefab");
            Assert.AreEqual($"PF_{id}", def.Prefab.name);
            Assert.AreEqual(pose, def.HoldPose);
            Assert.AreEqual(movingOnly, def.HoldPoseWhileMovingOnly);
        }
    }
}
