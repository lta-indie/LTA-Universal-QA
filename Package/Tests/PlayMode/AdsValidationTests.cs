using NUnit.Framework;

namespace LTA.UniversalQA
{
    public sealed class AdsValidationTests
    {
        [Test, Category("LTA.Ads")]
        public void FallbackRequiresTheGameFlowToContinueAfterTheFailure()
        {
            var provider = new FixtureProvider();
            Assert.That(QaAdsValidation.Evaluate(provider, QaAdFormat.Interstitial,
                new[] { QaAdEvent.Initialized, QaAdEvent.NoFill, QaAdEvent.FlowContinued }, true), Is.EqualTo("PASS"));
            Assert.That(QaAdsValidation.Evaluate(provider, QaAdFormat.Interstitial,
                new[] { QaAdEvent.Initialized, QaAdEvent.NoFill }, true), Is.EqualTo("FAIL"));
            Assert.That(QaAdsValidation.Evaluate(provider, QaAdFormat.Interstitial,
                new[] { QaAdEvent.Initialized, QaAdEvent.FlowContinued, QaAdEvent.NoFill }, true), Is.EqualTo("FAIL"));
        }

        [Test, Category("LTA.Ads")]
        public void RejectsPrematureAndDuplicateGrants()
        {
            var provider = new FixtureProvider();
            Assert.That(QaAdsValidation.Evaluate(provider, QaAdFormat.Rewarded, new[] { QaAdEvent.RewardGranted }, true), Is.EqualTo("FAIL"));
            var events = new[] { QaAdEvent.Initialized, QaAdEvent.Loaded, QaAdEvent.Shown, QaAdEvent.Closed,
                QaAdEvent.RewardCompleted, QaAdEvent.RewardGranted, QaAdEvent.FlowContinued };
            Assert.That(QaAdsValidation.Evaluate(provider, QaAdFormat.Rewarded, events, true), Is.EqualTo("PASS"));
            events[6] = QaAdEvent.RewardGranted;
            Assert.That(QaAdsValidation.Evaluate(provider, QaAdFormat.Rewarded, events, true), Is.EqualTo("FAIL"));
        }

        [Test, Category("LTA.Ads")]
        public void ProductionOrUnverifiedProvidersAreBlocked()
        {
            var provider = new FixtureProvider { VendorTestMode = false };
            Assert.That(QaAdsValidation.Evaluate(provider, QaAdFormat.Banner, System.Array.Empty<QaAdEvent>(), true), Is.EqualTo("BLOCKED"));
        }

        sealed class FixtureProvider : IQaAdsProvider
        {
            public bool SandboxOnly => true;
            public bool VendorTestMode { get; set; } = true;
            public QaAdsPolicy Policy => QaAdsPolicy.Enabled;
            public void ResetFixture() { }
        }
    }
}
