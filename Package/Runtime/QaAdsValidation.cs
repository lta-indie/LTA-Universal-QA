using System.Collections.Generic;

namespace LTA.UniversalQA
{
    public enum QaAdFormat { AppOpen, Interstitial, Rewarded, RewardedInterstitial, Banner, Mrec, Native }
    public enum QaAdsPolicy { Enabled, Disabled, Experimental, Unknown, NotVerified }
    public enum QaAdEvent
    {
        Initialized, Loaded, Shown, RewardCompleted, RewardGranted, Closed, FlowContinued,
        InitializationFailed, NoFill, LoadFailed, DisplayFailed, NetworkTimeout, Unsupported, Interrupted
    }

    public interface IQaAdsProvider : IQaService
    {
        bool VendorTestMode { get; }
        QaAdsPolicy Policy { get; }
    }

    public static class QaAdsValidation
    {
        // Evaluates observed callbacks. This API does not initialize or request ads.
        public static string Evaluate(IQaAdsProvider provider, QaAdFormat format, IEnumerable<QaAdEvent> events, bool deadlineExpired)
        {
            if (provider == null || !provider.SandboxOnly || !provider.VendorTestMode ||
                provider.Policy is not (QaAdsPolicy.Enabled or QaAdsPolicy.Experimental)) return "BLOCKED";

            var initialized = false;
            var loaded = false;
            var shown = false;
            var completed = false;
            var granted = false;
            var terminal = false;
            var failed = false;
            var continued = false;
            foreach (var observed in events)
            {
                switch (observed)
                {
                    case QaAdEvent.Initialized: initialized = true; break;
                    case QaAdEvent.Loaded: if (!initialized || terminal) return "FAIL"; loaded = true; break;
                    case QaAdEvent.Shown: if (!loaded || terminal) return "FAIL"; shown = true; break;
                    case QaAdEvent.RewardCompleted:
                        if (!shown || failed || format is not (QaAdFormat.Rewarded or QaAdFormat.RewardedInterstitial)) return "FAIL";
                        completed = true;
                        break;
                    case QaAdEvent.RewardGranted:
                        if (!completed || granted) return "FAIL";
                        granted = true;
                        break;
                    case QaAdEvent.FlowContinued: continued = terminal; break;
                    case QaAdEvent.Closed:
                        if (!shown) return "FAIL";
                        terminal = true;
                        break;
                    case QaAdEvent.InitializationFailed: case QaAdEvent.NoFill: case QaAdEvent.LoadFailed:
                    case QaAdEvent.DisplayFailed: case QaAdEvent.NetworkTimeout: case QaAdEvent.Unsupported: case QaAdEvent.Interrupted:
                        failed = terminal = true;
                        break;
                    default: return "FAIL";
                }
            }
            if (terminal && continued && (!completed || granted)) return "PASS";
            return deadlineExpired ? "FAIL" : "NOT_RUN";
        }
    }
}
