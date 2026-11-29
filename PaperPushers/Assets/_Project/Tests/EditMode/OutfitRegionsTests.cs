using NUnit.Framework;
using PaperPushers.Player;

namespace PaperPushers.Tests
{
    public class OutfitRegionsTests
    {
        [TestCase("spine_02", OutfitRegion.Shirt)]
        [TestCase("upperarm_l", OutfitRegion.Shirt)]
        [TestCase("lowerarm_r", OutfitRegion.Shirt)]
        [TestCase("clavicle_l", OutfitRegion.Shirt)]
        [TestCase("pelvis", OutfitRegion.Trousers)]
        [TestCase("thigh_r", OutfitRegion.Trousers)]
        [TestCase("calf_l", OutfitRegion.Trousers)]
        [TestCase("foot_l", OutfitRegion.Shoes)]
        [TestCase("ball_r", OutfitRegion.Shoes)]
        [TestCase("Head", OutfitRegion.Skin)]
        [TestCase("neck_01", OutfitRegion.Skin)]
        [TestCase("hand_l", OutfitRegion.Skin)]
        [TestCase("index_02_r", OutfitRegion.Skin)]
        [TestCase("", OutfitRegion.Skin)]
        public void BoneMapsToOutfitRegion(string bone, OutfitRegion expected) =>
            Assert.That(OutfitRegions.ForBone(bone), Is.EqualTo(expected));
    }
}
