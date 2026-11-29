using NUnit.Framework;

namespace LTA.UniversalQA
{
    public sealed class SdkInventoryTests
    {
        [Test]
        public void UsesKnownPackageIdentitiesAndKeepsAdsScope()
        {
            Assert.That(SdkInventory.Identify("com.unity.services.levelplay", true), Is.EqualTo("LevelPlay"));
            Assert.That(SdkInventory.Identify("com.google.ads.mobile.mediation.example", true), Is.EqualTo("Google Mobile Ads mediation"));
            Assert.That(SdkInventory.Identify("example.applovinNameOnly", true), Is.Null);
            Assert.That(SdkInventory.Identify("com.unity.purchasing", true), Is.Null);
            Assert.That(SdkInventory.Identify("com.unity.purchasing", false), Is.EqualTo("Unity IAP"));
        }
    }
}
