using NUnit.Framework;
using PaperPushers.Interaction;
using UnityEngine;

namespace PaperPushers.Tests
{
    public class CarryRulesTests
    {
        [Test]
        public void NormalItem_OnlyOneHolder()
        {
            Assert.That(CarryRules.CanGrab(false, false, isHeavy: false, currentHolders: 0), Is.True);
            Assert.That(CarryRules.CanGrab(false, false, isHeavy: false, currentHolders: 1), Is.False, "two players can't grab the same item");
        }

        [Test]
        public void FullHandsCantGrab() =>
            Assert.That(CarryRules.CanGrab(carrierHandsFull: true, false, false, 0), Is.False);

        [Test]
        public void CantGrabTheSameItemTwice() =>
            Assert.That(CarryRules.CanGrab(false, carrierAlreadyHoldsThis: true, isHeavy: true, currentHolders: 1), Is.False);

        [Test]
        public void HeavyItem_TwoHoldersMax()
        {
            Assert.That(CarryRules.CanGrab(false, false, true, 0), Is.True);
            Assert.That(CarryRules.CanGrab(false, false, true, 1), Is.True);
            Assert.That(CarryRules.CanGrab(false, false, true, 2), Is.False);
        }

        [Test]
        public void HeavyItem_LiftsOnlyWithTwo()
        {
            Assert.That(CarryRules.IsLifted(isHeavy: true, holders: 1), Is.False);
            Assert.That(CarryRules.IsLifted(isHeavy: true, holders: 2), Is.True);
            Assert.That(CarryRules.IsLifted(isHeavy: false, holders: 1), Is.True);
            Assert.That(CarryRules.IsLifted(isHeavy: false, holders: 0), Is.False);
        }

        [Test]
        public void HeavyCarry_BreaksWhenCarriersPullApart()
        {
            Assert.That(CarryRules.HeavyCarryBroken(Vector3.zero, new Vector3(1f, 0f, 0f)), Is.False);
            Assert.That(CarryRules.HeavyCarryBroken(Vector3.zero, new Vector3(3.5f, 0f, 0f)), Is.True);
        }

        [Test]
        public void ItemFlagsAreReadable()
        {
            ItemDefinition pizza = ItemDefinition.Create("pizza", "Pizza Box", ItemFlags.Contraband | ItemFlags.Heavy);
            Assert.That(pizza.Has(ItemFlags.Heavy), Is.True);
            Assert.That(pizza.Has(ItemFlags.Contraband), Is.True);
            Assert.That(pizza.Has(ItemFlags.Smelly), Is.False);
        }
    }
}
