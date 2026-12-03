using System;
using System.Collections;
using System.Collections.Generic;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// AdMob interstitial between levels, with the UMP consent message (EEA / UK / CH, US states) first.
    /// Shown after the vehicle reaches the flag and before the win panel's Next button (AdMob's recommended spot),
    /// never in the first levels, never twice within the cooldown and never waited for: no ad ready = no ad.
    /// Editor and development builds use Google's test ad unit; release builds use the real one.
    /// </summary>
    public class AdsManager : MonoBehaviour
    {
        const string AndroidUnitReal = "ca-app-pub-4375620462738637/5091956131";
        const string AndroidUnitTest = "ca-app-pub-3940256099942544/1033173712";   // Google's sample interstitial
        const string IosUnitTest = "ca-app-pub-3940256099942544/4411468910";

        /// <summary>Level index (0-based) from which interstitials may show: level 5 on.</summary>
        public static int FirstAdLevel = 4;
        /// <summary>Seconds that must pass between two interstitials.</summary>
        public static float Cooldown = 75f;

        static AdsManager instance;
        InterstitialAd ad;
        bool adsStarted, loading, showing;
        float retryDelay = 2f;
        float lastShownAt = -9999f;
        Action pendingDone;
        readonly Queue<Action> mainThread = new Queue<Action>();

        static string UnitId
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return Application.platform == RuntimePlatform.IPhonePlayer ? IosUnitTest : AndroidUnitTest;
#elif UNITY_ANDROID
                return AndroidUnitReal;
#else
                return IosUnitTest;
#endif
            }
        }

        public static void Create(GameObject host)
        {
            if (instance) return;
            instance = host.AddComponent<AdsManager>();
        }

        /// <summary>The consent message has to be reachable again from the game (Settings → Privacy options).</summary>
        public static bool PrivacyOptionsRequired
        {
            get
            {
                try { return ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required; }
                catch { return false; }
            }
        }

        public static void ShowPrivacyOptions(Action done = null)
        {
            ConsentForm.ShowPrivacyOptionsForm(err =>
            {
                if (err != null) Debug.LogWarning("[Ads] privacy options: " + err.Message);
                Post(() => { instance?.StartAdsIfAllowed(); done?.Invoke(); });
            });
        }

        static void Post(Action a) { if (instance) lock (instance.mainThread) instance.mainThread.Enqueue(a); }

        void Update()
        {
            while (true)
            {
                Action a;
                lock (mainThread) { if (mainThread.Count == 0) break; a = mainThread.Dequeue(); }
                try { a(); } catch (Exception e) { Debug.LogException(e); }
            }
        }

        void Start()
        {
            // SDK callbacks may come on other threads: everything is posted to Update (Post)
            // returning players who already answered can start loading right away
            StartAdsIfAllowed();
            var request = new ConsentRequestParameters();
            ConsentInformation.Update(request, updateError =>
            {
                if (updateError != null) Debug.LogWarning("[Ads] consent update: " + updateError.Message);
                ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
                {
                    if (formError != null) Debug.LogWarning("[Ads] consent form: " + formError.Message);
                    Post(StartAdsIfAllowed);
                });
            });
        }

        void StartAdsIfAllowed()
        {
            bool allowed;
            try { allowed = ConsentInformation.CanRequestAds(); } catch { allowed = false; }
#if UNITY_EDITOR
            allowed = true;   // the editor's placeholder consent never grants: still show the placeholder ad to test the flow
#endif
            if (!allowed || adsStarted) return;
            adsStarted = true;
            MobileAds.Initialize(status => Post(Load));
        }

        void Load()
        {
            if (loading || showing || (ad != null && ad.CanShowAd())) return;
            loading = true;
            InterstitialAd.Load(UnitId, new AdRequest(), (InterstitialAd loaded, LoadAdError error) => Post(() =>
            {
                loading = false;
                if (error != null || loaded == null)
                {
                    Debug.Log("[Ads] interstitial failed to load: " + (error != null ? error.GetMessage() : "null ad"));
                    StartCoroutine(RetryLater());
                    return;
                }
                retryDelay = 2f;
                ad = loaded;
                ad.OnAdFullScreenContentClosed += () => Post(() => Finish(true));
                ad.OnAdFullScreenContentFailed += e => Post(() => { Debug.LogWarning("[Ads] show failed: " + e.GetMessage()); Finish(false); });
            }));
        }

        IEnumerator RetryLater()
        {
            yield return new WaitForSecondsRealtime(retryDelay);
            retryDelay = Mathf.Min(retryDelay * 2f, 60f);
            Load();
        }

        /// <summary>
        /// After a level: shows the interstitial if one is ready and allowed, then calls done (always exactly once,
        /// straight away when no ad is shown).
        /// </summary>
        public static void ShowAfterLevel(int levelIndex, Action done)
        {
            if (!instance) { done?.Invoke(); return; }
            instance.TryShow(levelIndex, done);
        }

        void TryShow(int levelIndex, Action done)
        {
            string skip = null;
            if (levelIndex < FirstAdLevel) skip = "early_level";
            else if (Time.realtimeSinceStartup - lastShownAt < Cooldown) skip = "cooldown";
            else if (ad == null || !ad.CanShowAd()) skip = "not_loaded";
            if (skip != null)
            {
                GameAnalytics.InterstitialSkipped(levelIndex, skip);
                if (skip == "not_loaded") Load();
                done?.Invoke();
                return;
            }
            showing = true;
            pendingDone = done;
            lastShownAt = Time.realtimeSinceStartup;
            AudioListener.pause = true;
            GameAnalytics.InterstitialShown(levelIndex);
            ad.Show();
        }

        void Finish(bool shown)
        {
            AudioListener.pause = false;
            showing = false;
            if (!shown) lastShownAt = -9999f;
            if (ad != null) { ad.Destroy(); ad = null; }
            var d = pendingDone; pendingDone = null;
            d?.Invoke();
            Load();   // the next one is ready by the next level
        }

        void OnDestroy()
        {
            if (ad != null) ad.Destroy();
            if (instance == this) instance = null;
        }
    }
}
