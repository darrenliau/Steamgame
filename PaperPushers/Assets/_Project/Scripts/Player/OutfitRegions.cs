namespace PaperPushers.Player
{
    /// <summary>
    /// Which part of the outfit a body vertex belongs to, decided by its most influential bone
    /// (Quaternius / UE-style bone names). Stored in mesh vertex colours at import time and read by the
    /// "PaperPushers/Character" shader: R = shirt, G = trousers, B = shoes, black = skin.
    /// </summary>
    public enum OutfitRegion { Skin, Shirt, Trousers, Shoes }

    public static class OutfitRegions
    {
        public static OutfitRegion ForBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
                return OutfitRegion.Skin;
            string b = boneName.ToLowerInvariant();

            if (b.StartsWith("foot") || b.StartsWith("ball") || b.StartsWith("toe"))
                return OutfitRegion.Shoes;
            if (b.StartsWith("pelvis") || b.StartsWith("thigh") || b.StartsWith("calf") || b == "root")
                return OutfitRegion.Trousers;
            if (b.StartsWith("spine") || b.StartsWith("clavicle") || b.StartsWith("upperarm") || b.StartsWith("lowerarm"))
                return OutfitRegion.Shirt;
            // head, neck, hands, fingers, twist helpers we don't know about → skin
            return OutfitRegion.Skin;
        }

        /// <summary>Arm bones (upper arm → fingertips): what the first-person viewmodel shows.</summary>
        public static bool IsArmBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
                return false;
            string b = boneName.ToLowerInvariant();
            return b.StartsWith("upperarm") || b.StartsWith("lowerarm") || b.StartsWith("hand") ||
                   b.StartsWith("thumb") || b.StartsWith("index") || b.StartsWith("middle") ||
                   b.StartsWith("ring") || b.StartsWith("pinky");
        }
    }
}
