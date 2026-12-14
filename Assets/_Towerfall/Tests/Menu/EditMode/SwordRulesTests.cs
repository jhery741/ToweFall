using NUnit.Framework;
using Towerfall.Netcode;
using UnityEngine;

namespace Towerfall.Tests.Menu
{
    /// <summary>Hit rules of the basic sword attack (NetSword applies them on the host).</summary>
    public class SwordRulesTests
    {
        const float Reach = 1.55f, Half = 100f, MinY = -0.6f, MaxY = 2.3f, Close = 0.8f;
        static bool Hit(Vector3 target) => SwordRules.InSlash(Vector3.zero, Vector3.forward, target, Reach, Half, MinY, MaxY, Close);

        [Test]
        public void InFront_WithinReach_IsHit_BeyondReach_IsNot()
        {
            Assert.IsTrue(Hit(new Vector3(0f, 1f, 1.2f)));
            Assert.IsTrue(Hit(new Vector3(0.6f, 0.5f, 1.0f)));
            Assert.IsFalse(Hit(new Vector3(0f, 1f, 1.8f)), "out of reach");
        }

        [Test]
        public void Behind_IsNotHit_EvenClose()
        {
            Assert.IsFalse(Hit(new Vector3(0f, 1f, -1.2f)));
            Assert.IsFalse(Hit(new Vector3(0.1f, 1f, -0.6f)), "close but behind");
        }

        [Test]
        public void VeryClose_IsHit_EvenOnTheSide()
        {
            Assert.IsTrue(Hit(new Vector3(0.5f, 1f, 0.05f)), "pressed against the attacker, at its side");
            Assert.IsTrue(Hit(new Vector3(0f, 1f, 0f)), "same position");
        }

        [Test]
        public void TooHighOrTooLow_IsNotHit()
        {
            Assert.IsFalse(Hit(new Vector3(0f, 3f, 1f)));
            Assert.IsFalse(Hit(new Vector3(0f, -1.5f, 1f)));
        }

        [Test]
        public void ImpactWindows()
        {
            var a = new Vector2(0.15f, 0.36f); var b = new Vector2(0.58f, 0.82f);
            Assert.AreEqual(0, SwordRules.Window(0.05f, a, b));
            Assert.AreEqual(1, SwordRules.Window(0.2f, a, b));
            Assert.AreEqual(0, SwordRules.Window(0.45f, a, b), "between the slashes: no hit");
            Assert.AreEqual(2, SwordRules.Window(0.7f, a, b));
            Assert.AreEqual(0, SwordRules.Window(1.0f, a, b));
        }
    }
}
