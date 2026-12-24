package com.emperorsmartsolutions.snackandladder.ads;

import android.app.Activity;
import android.content.Context;
import android.graphics.Insets;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.util.DisplayMetrics;
import android.util.Log;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.ViewParent;
import android.view.WindowInsets;
import android.widget.FrameLayout;

import androidx.annotation.NonNull;

import com.google.android.gms.ads.AdError;
import com.google.android.gms.ads.AdListener;
import com.google.android.gms.ads.AdRequest;
import com.google.android.gms.ads.AdSize;
import com.google.android.gms.ads.AdView;
import com.google.android.gms.ads.FullScreenContentCallback;
import com.google.android.gms.ads.LoadAdError;
import com.google.android.gms.ads.MobileAds;
import com.google.android.gms.ads.RequestConfiguration;
import com.google.android.gms.ads.ResponseInfo;
import com.google.android.gms.ads.initialization.AdapterStatus;
import com.google.android.gms.ads.interstitial.InterstitialAd;
import com.google.android.gms.ads.interstitial.InterstitialAdLoadCallback;
import com.google.android.gms.ads.rewarded.RewardedAd;
import com.google.android.gms.ads.rewarded.RewardedAdLoadCallback;
import com.google.android.ump.ConsentInformation;
import com.google.android.ump.ConsentRequestParameters;
import com.google.android.ump.UserMessagingPlatform;
import com.unity3d.ads.IUnityAdsInitializationListener;
import com.unity3d.ads.IUnityAdsLoadListener;
import com.unity3d.ads.IUnityAdsShowListener;
import com.unity3d.ads.UnityAds;
import com.unity3d.ads.UnityAdsLoadOptions;
import com.unity3d.ads.UnityAdsShowOptions;
import com.unity3d.ads.metadata.MetaData;
import com.unity3d.player.UnityPlayer;
import com.unity3d.services.banners.BannerErrorInfo;
import com.unity3d.services.banners.BannerView;
import com.unity3d.services.banners.UnityBannerSize;

import org.json.JSONObject;

import java.lang.ref.WeakReference;
import java.util.Map;

/**
 * Unified 100% native Android UI-thread Ads Bridge for The Snack & Ladder Multiplayer.
 * Modeled on LudoVibe's proven LudoraAdsBridge to completely bypass Unity 2022.3 GMA C# wrapper
 * issues on Unity 6 GameActivity:
 * - Resolves Google UMP 4.0 consent on Android's UI thread (with offline backoff retry).
 * - Initializes Google Mobile Ads (primary) AND Unity Ads 4.22 (direct fallback) in parallel
 *   immediately once advertising consent is resolved.
 * - Pre-attaches AdMob AdView and Unity Ads BannerView inside an Edge-to-Edge bottom-inset
 *   FrameLayout BEFORE calling loadAd() / load().
 * - Seamless primary AdMob -> secondary Unity Ads failover (Banner_Android / Interstitial_Android /
 *   Rewarded_Android with automatic secondary failover to BP_* placements) across all 3 formats.
 */
public final class SnackAdsBridge {
    private static final String TAG = "SnackAds";
    private static final Handler sMainHandler = new Handler(Looper.getMainLooper());
    private static final long[] RETRY_DELAYS_MS = new long[] { 5000L, 15000L, 30000L, 60000L };

    private static WeakReference<Activity> sActivityRef = new WeakReference<>(null);
    private static WeakReference<Activity> sBannerHostActivityRef = new WeakReference<>(null);
    private static String sCallbackObject = "";

    // AdMob config
    private static String sBannerUnitId = "";
    private static String sInterstitialUnitId = "";
    private static String sRewardedUnitId = "";
    private static String sMaxAdContentRating = "T";
    private static boolean sTagChildDirected = false;
    private static boolean sTagUnderAge = false;
    private static boolean sIsTestMode = false;

    // Unity Ads direct fallback config (primary Waterfall/Unified -> secondary BP_*)
    private static String sUnityGameId = "";
    private static String sUnityBannerPrimary = "";
    private static String sUnityBannerSecondary = "";
    private static String sUnityInterPrimary = "";
    private static String sUnityInterSecondary = "";
    private static String sUnityRewPrimary = "";
    private static String sUnityRewSecondary = "";

    // Lifecycle state
    private static ConsentInformation sConsentInfo;
    private static boolean sConsentFlowInFlight = false;
    private static boolean sCanRequestAds = false;
    private static boolean sPrivacyOptionsRequired = false;
    private static int sConsentRetryAttempt = 0;

    private static boolean sAdSdksStartRequested = false;
    private static boolean sAdMobInitialized = false;
    private static boolean sUnityInitialized = false;
    private static boolean sUnityInitializing = false;
    private static boolean sFullScreenShowing = false;
    private static boolean sBannerVisibleRequested = false;

    // Shared bottom Edge-to-Edge Banner host + views
    private static FrameLayout sBannerHost = null;
    private static AdView sAdMobBannerView = null;
    private static boolean sAdMobBannerLoaded = false;
    private static boolean sAdMobBannerLoading = false;
    private static int sAdMobBannerRetryAttempt = 0;

    private static BannerView sUnityBannerView = null;
    private static boolean sUnityBannerLoaded = false;
    private static boolean sUnityBannerLoading = false;
    private static int sUnityBannerRetryAttempt = 0;

    // Interstitial slots
    private static InterstitialAd sAdMobInterstitial = null;
    private static boolean sAdMobInterLoading = false;
    private static int sAdMobInterRetryAttempt = 0;

    private static boolean sUnityInterReady = false;
    private static boolean sUnityInterLoading = false;
    private static String sUnityInterLoadedPlacement = "";
    private static int sUnityInterRetryAttempt = 0;

    // Rewarded slots
    private static RewardedAd sAdMobRewarded = null;
    private static boolean sAdMobRewLoading = false;
    private static int sAdMobRewRetryAttempt = 0;

    private static boolean sUnityRewReady = false;
    private static boolean sUnityRewLoading = false;
    private static String sUnityRewLoadedPlacement = "";
    private static int sUnityRewRetryAttempt = 0;
    private static boolean sCurrentRewardEarned = false;

    // Concise live diagnostics for Logcat & Debug QA strip
    private static String sUmpDiag = "INIT";
    private static String sAdMobDiag = "IDLE";
    private static String sUnityDiag = "IDLE";
    private static String sBannerDiag = "OFF";

    private SnackAdsBridge() {}

    public static void initializeWithConsent(
            final Activity activity,
            final String callbackGameObject,
            final String bannerUnitId,
            final String interstitialUnitId,
            final String rewardedUnitId,
            final String unityGameId,
            final String unityBannerPrimary,
            final String unityBannerSecondary,
            final String unityInterPrimary,
            final String unityInterSecondary,
            final String unityRewPrimary,
            final String unityRewSecondary,
            final String maxAdContentRating,
            final boolean tagChildDirected,
            final boolean tagUnderAge,
            final boolean isTestMode) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        sCallbackObject = trimOrEmpty(callbackGameObject);
        sBannerUnitId = trimOrEmpty(bannerUnitId);
        sInterstitialUnitId = trimOrEmpty(interstitialUnitId);
        sRewardedUnitId = trimOrEmpty(rewardedUnitId);

        sUnityGameId = trimOrEmpty(unityGameId);
        sUnityBannerPrimary = trimOrEmpty(unityBannerPrimary);
        sUnityBannerSecondary = trimOrEmpty(unityBannerSecondary);
        sUnityInterPrimary = trimOrEmpty(unityInterPrimary);
        sUnityInterSecondary = trimOrEmpty(unityInterSecondary);
        sUnityRewPrimary = trimOrEmpty(unityRewPrimary);
        sUnityRewSecondary = trimOrEmpty(unityRewSecondary);

        sMaxAdContentRating = trimOrEmpty(maxAdContentRating).isEmpty() ? "T" : trimOrEmpty(maxAdContentRating);
        sTagChildDirected = tagChildDirected;
        sTagUnderAge = tagUnderAge;
        sIsTestMode = isTestMode;

        Log.i(TAG, "initializeWithConsent(mode=" + (sIsTestMode ? "TEST" : "LIVE")
                + ", banner=" + sBannerUnitId
                + ", inter=" + sInterstitialUnitId
                + ", rew=" + sRewardedUnitId
                + ", unityGameId=" + sUnityGameId
                + ", unityPlacements=[" + sUnityBannerPrimary + "," + sUnityInterPrimary + "," + sUnityRewPrimary + "])");

        activity.runOnUiThread(() -> {
            if (sAdMobInitialized || sUnityInitialized) {
                emitSdkReady("already_ready", getDiagnosticsSummary());
                return;
            }
            requestUmpConsentOnUiThread(activity);
        });
    }

    public static void retryConsentIfNeeded(final Activity activity) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        if (sCanRequestAds && (sAdMobInitialized || sUnityInitialized)) return;
        activity.runOnUiThread(() -> requestUmpConsentOnUiThread(activity));
    }

    private static void requestUmpConsentOnUiThread(final Activity activity) {
        if (activity == null || sConsentFlowInFlight) return;
        sConsentFlowInFlight = true;
        sUmpDiag = "REQ";
        emitDiagnostic();

        try {
            ConsentRequestParameters params = new ConsentRequestParameters.Builder()
                    .setTagForUnderAgeOfConsent(sTagUnderAge)
                    .build();
            sConsentInfo = UserMessagingPlatform.getConsentInformation(activity);

            sConsentInfo.requestConsentInfoUpdate(
                    activity,
                    params,
                    () -> UserMessagingPlatform.loadAndShowConsentFormIfRequired(
                            activity,
                            formError -> {
                                sConsentFlowInFlight = false;
                                if (formError != null) {
                                    Log.w(TAG, "UMP form error (" + formError.getErrorCode() + "): " + formError.getMessage());
                                }
                                onConsentResolved(activity, false);
                            }),
                    requestError -> {
                        sConsentFlowInFlight = false;
                        Log.w(TAG, "UMP update error (" + requestError.getErrorCode() + "): " + requestError.getMessage());
                        sUmpDiag = "ERR_" + requestError.getErrorCode();
                        onConsentResolved(activity, true);
                    });

            // Fast-path: if consent was already resolved in a previous session or region does not require a form
            if (sConsentInfo.canRequestAds()) {
                onConsentResolved(activity, false);
            }
        } catch (Throwable t) {
            sConsentFlowInFlight = false;
            sUmpDiag = "EXC";
            Log.w(TAG, "UMP initialize exception: " + t.getMessage());
            emitConsentEvent(false, false);
            scheduleConsentRetry();
        }
    }

    private static void onConsentResolved(final Activity activity, final boolean hadUpdateError) {
        boolean canRequest = sConsentInfo != null && sConsentInfo.canRequestAds();
        boolean privacyOptionsReq = sConsentInfo != null &&
                sConsentInfo.getPrivacyOptionsRequirementStatus() ==
                        ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;

        sCanRequestAds = canRequest;
        sPrivacyOptionsRequired = privacyOptionsReq;
        if (canRequest) {
            sConsentRetryAttempt = 0;
            sUmpDiag = "OK";
        } else if (!hadUpdateError) {
            sUmpDiag = "DENIED";
        }

        applyUnityPrivacyConsent(activity.getApplicationContext(), canRequest);
        emitConsentEvent(canRequest, privacyOptionsReq);
        emitDiagnostic();

        if (!canRequest) {
            if (hadUpdateError) {
                scheduleConsentRetry();
            }
            return;
        }

        if (sAdSdksStartRequested) {
            return;
        }
        sAdSdksStartRequested = true;

        // 1. Initialize Google Mobile Ads (primary)
        initializeAdMobOnUiThread(activity);

        // 2. Initialize Unity Ads 4.22 (direct client-side fallback when AdMob returns NO_FILL)
        initializeUnityFallbackOnUiThread(activity);
    }

    private static void scheduleConsentRetry() {
        if (sCanRequestAds || sConsentRetryAttempt >= 4) return;
        long delay = getRetryDelayMs(sConsentRetryAttempt++);
        Log.i(TAG, "Scheduling UMP consent retry #" + sConsentRetryAttempt + " in " + (delay / 1000L) + "s");
        sMainHandler.postDelayed(() -> {
            Activity act = getLiveActivity(null);
            if (act != null && !sCanRequestAds) {
                requestUmpConsentOnUiThread(act);
            }
        }, delay);
    }

    private static void initializeAdMobOnUiThread(final Activity activity) {
        try {
            sAdMobDiag = "INIT";
            RequestConfiguration.Builder cfgBuilder = new RequestConfiguration.Builder()
                    .setMaxAdContentRating(parseContentRating(sMaxAdContentRating))
                    .setTagForChildDirectedTreatment(sTagChildDirected
                            ? RequestConfiguration.TAG_FOR_CHILD_DIRECTED_TREATMENT_TRUE
                            : RequestConfiguration.TAG_FOR_CHILD_DIRECTED_TREATMENT_UNSPECIFIED)
                    .setTagForUnderAgeOfConsent(sTagUnderAge
                            ? RequestConfiguration.TAG_FOR_UNDER_AGE_OF_CONSENT_TRUE
                            : RequestConfiguration.TAG_FOR_UNDER_AGE_OF_CONSENT_UNSPECIFIED);
            MobileAds.setRequestConfiguration(cfgBuilder.build());

            MobileAds.initialize(activity.getApplicationContext(), initStatus -> sMainHandler.post(() -> {
                sAdMobInitialized = true;
                sAdMobDiag = "OK";
                StringBuilder summary = new StringBuilder();
                Map<String, AdapterStatus> map = initStatus.getAdapterStatusMap();
                for (Map.Entry<String, AdapterStatus> entry : map.entrySet()) {
                    AdapterStatus st = entry.getValue();
                    Log.i(TAG, "Mediation adapter " + entry.getKey() + " -> " + st.getInitializationState()
                            + " (" + st.getDescription() + ", " + st.getLatency() + "ms)");
                    if (summary.length() > 0) summary.append(",");
                    summary.append(entry.getKey()).append(":").append(st.getInitializationState());
                }
                emitSdkReady("admob_ready", summary.toString());
                emitDiagnostic();

                Activity act = getLiveActivity(activity);
                if (act != null) {
                    preloadAdMobInterstitial(act);
                    preloadAdMobRewarded(act);
                    if (sBannerVisibleRequested && !sFullScreenShowing) {
                        setBannerVisible(act, true);
                    }
                }
            }));
        } catch (Throwable t) {
            sAdMobDiag = "EXC";
            Log.w(TAG, "MobileAds.initialize exception: " + t.getMessage());
            emitDiagnostic();
        }
    }

    private static void applyUnityPrivacyConsent(final Context appContext, final boolean granted) {
        if (appContext == null) return;
        try {
            MetaData gdprMeta = new MetaData(appContext);
            gdprMeta.set("gdpr.consent", granted);
            gdprMeta.commit();

            MetaData privacyMeta = new MetaData(appContext);
            privacyMeta.set("privacy.consent", granted);
            privacyMeta.commit();

            try {
                UnityAds.setUserConsent(granted);
            } catch (Throwable ignored) {}
            Log.i(TAG, "Unity Ads privacy consent applied: granted=" + granted);
        } catch (Throwable t) {
            Log.w(TAG, "Unity Ads consent metadata warning: " + t.getMessage());
        }
    }

    private static void initializeUnityFallbackOnUiThread(final Activity activity) {
        if (sUnityGameId.isEmpty() || sUnityInitialized || sUnityInitializing) return;
        sUnityInitializing = true;
        sUnityDiag = "INIT";
        try {
            if (UnityAds.isInitialized()) {
                onUnityFallbackReady(activity);
                return;
            }
            UnityAds.initialize(
                    activity.getApplicationContext(),
                    sUnityGameId,
                    sIsTestMode,
                    new IUnityAdsInitializationListener() {
                        @Override
                        public void onInitializationComplete() {
                            sMainHandler.post(() -> onUnityFallbackReady(activity));
                        }

                        @Override
                        public void onInitializationFailed(UnityAds.UnityAdsInitializationError error, String message) {
                            sMainHandler.post(() -> {
                                sUnityInitializing = false;
                                sUnityDiag = "ERR_" + error;
                                Log.w(TAG, "Unity Ads fallback init failed: " + error + " - " + message);
                                emitDiagnostic();
                            });
                        }
                    });
        } catch (Throwable t) {
            sUnityInitializing = false;
            sUnityDiag = "EXC";
            Log.w(TAG, "UnityAds.initialize exception: " + t.getMessage());
            emitDiagnostic();
        }
    }

    private static void onUnityFallbackReady(final Activity fallbackActivity) {
        sUnityInitializing = false;
        sUnityInitialized = true;
        sUnityDiag = "OK";
        Log.i(TAG, "Unity Ads fallback initialized (gameId=" + sUnityGameId + ", testMode=" + sIsTestMode + ")");
        emitSdkReady("unity_fallback_ready", "UnityAds:" + sUnityGameId);
        emitDiagnostic();

        preloadUnityInterstitial(false);
        preloadUnityRewarded(false);

        Activity act = getLiveActivity(fallbackActivity);
        if (act != null && sBannerVisibleRequested && !sFullScreenShowing && !sAdMobBannerLoaded) {
            showUnityFallbackBanner(act, false);
        }
    }

    public static void showPrivacyOptionsForm(final Activity activity) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        activity.runOnUiThread(() -> {
            try {
                UserMessagingPlatform.showPrivacyOptionsForm(activity, formError -> {
                    boolean canReq = sConsentInfo != null && sConsentInfo.canRequestAds();
                    boolean privReq = sConsentInfo != null &&
                            sConsentInfo.getPrivacyOptionsRequirementStatus() ==
                                    ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
                    sCanRequestAds = canReq;
                    sPrivacyOptionsRequired = privReq;
                    applyUnityPrivacyConsent(activity.getApplicationContext(), canReq);
                    emitConsentEvent(canReq, privReq);
                    if (canReq && !sAdSdksStartRequested) {
                        onConsentResolved(activity, false);
                    }
                });
            } catch (Throwable t) {
                Log.w(TAG, "showPrivacyOptionsForm failed: " + t.getMessage());
            }
        });
    }

    // ==================== STATE QUERIES ====================

    public static boolean isInitialized() {
        return sAdMobInitialized || sUnityInitialized;
    }

    public static boolean isPrivacyOptionsRequired() {
        return sPrivacyOptionsRequired;
    }

    public static boolean isInterstitialReady() {
        return !sFullScreenShowing && (sAdMobInterstitial != null || sUnityInterReady);
    }

    public static boolean isRewardedReady() {
        return !sFullScreenShowing && (sAdMobRewarded != null || sUnityRewReady);
    }

    public static boolean isBannerVisible() {
        return sBannerVisibleRequested && !sFullScreenShowing && (sAdMobBannerLoaded || sUnityBannerLoaded)
                && sBannerHost != null && sBannerHost.getVisibility() == View.VISIBLE;
    }

    public static String getDiagnosticsSummary() {
        String intStatus = sAdMobInterstitial != null ? "AdMob" : (sUnityInterReady ? "Unity" : (sAdMobInterLoading || sUnityInterLoading ? "Load" : "None"));
        String rewStatus = sAdMobRewarded != null ? "AdMob" : (sUnityRewReady ? "Unity" : (sAdMobRewLoading || sUnityRewLoading ? "Load" : "None"));
        return (sIsTestMode ? "TEST" : "LIVE")
                + " | UMP:" + sUmpDiag
                + " | AdMob:" + sAdMobDiag
                + " | Unity:" + sUnityDiag
                + " | Ban:" + sBannerDiag
                + " | Int:" + intStatus
                + " | Rew:" + rewStatus;
    }

    // ==================== BANNER (PRE-ATTACHED + EDGE-TO-EDGE SAFE + DUAL NETWORK) ====================

    public static void setBannerVisible(final Activity activity, final boolean visible) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        sBannerVisibleRequested = visible;

        activity.runOnUiThread(() -> {
            try {
                if (!visible || sFullScreenShowing) {
                    if (sBannerHost != null) sBannerHost.setVisibility(View.GONE);
                    sBannerDiag = "HIDDEN";
                    emitBannerState(false, "");
                    emitDiagnostic();
                    return;
                }

                if (!sCanRequestAds) {
                    sBannerDiag = "WAIT_UMP";
                    emitDiagnostic();
                    return;
                }

                ensureBannerHostAttached(activity);
                if (sBannerHost != null) {
                    sBannerHost.setVisibility(View.VISIBLE);
                }

                // 1. Primary: AdMob Anchored Adaptive Banner
                if (sAdMobInitialized && !sBannerUnitId.isEmpty()) {
                    if (sAdMobBannerLoaded && sAdMobBannerView != null) {
                        if (sUnityBannerView != null) sUnityBannerView.setVisibility(View.GONE);
                        sAdMobBannerView.setVisibility(View.VISIBLE);
                        sBannerDiag = "AdMob";
                        emitBannerState(true, "admob");
                        emitDiagnostic();
                        return;
                    }

                    if (!sAdMobBannerLoading) {
                        loadAdMobBannerOnUiThread(activity);
                    }

                    // While AdMob banner loads or if previously failed, display Unity Ads fallback if already ready
                    if (sUnityBannerLoaded && sUnityBannerView != null) {
                        if (sAdMobBannerView != null) sAdMobBannerView.setVisibility(View.GONE);
                        sUnityBannerView.setVisibility(View.VISIBLE);
                        sBannerDiag = "Unity";
                        emitBannerState(true, "unity_fallback");
                        emitDiagnostic();
                    }
                    return;
                }

                // 2. If AdMob is not ready yet, request Unity Ads fallback directly
                if (sUnityInitialized && !sUnityBannerPrimary.isEmpty()) {
                    showUnityFallbackBanner(activity, false);
                }
            } catch (Throwable t) {
                Log.w(TAG, "setBannerVisible failed: " + t.getMessage());
            }
        });
    }

    public static void refreshBannerForOrientation(final Activity activity) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        activity.runOnUiThread(() -> {
            destroyAdMobBannerViewOnly();
            destroyUnityBannerViewOnly();
            updateBannerHostBottomMargin(activity);
            if (sBannerVisibleRequested && !sFullScreenShowing && sCanRequestAds) {
                setBannerVisible(activity, true);
            }
        });
    }

    private static void ensureBannerHostAttached(final Activity activity) {
        if (activity == null) return;
        if (sBannerHost != null && sBannerHostActivityRef.get() == activity && sBannerHost.getParent() != null) {
            updateBannerHostBottomMargin(activity);
            return;
        }

        // Activity changed or host not created yet — recreate cleanly
        destroyAdMobBannerViewOnly();
        destroyUnityBannerViewOnly();
        if (sBannerHost != null) {
            ViewParent p = sBannerHost.getParent();
            if (p instanceof ViewGroup) ((ViewGroup) p).removeView(sBannerHost);
            sBannerHost = null;
        }

        sBannerHost = new FrameLayout(activity);
        sBannerHostActivityRef = new WeakReference<>(activity);
        FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT,
                ViewGroup.LayoutParams.WRAP_CONTENT,
                Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
        lp.bottomMargin = getBottomSystemBarInsetPx(activity);
        activity.addContentView(sBannerHost, lp);
    }

    private static void updateBannerHostBottomMargin(final Activity activity) {
        if (sBannerHost == null || activity == null) return;
        ViewGroup.LayoutParams raw = sBannerHost.getLayoutParams();
        if (raw instanceof FrameLayout.LayoutParams) {
            FrameLayout.LayoutParams flp = (FrameLayout.LayoutParams) raw;
            flp.gravity = Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL;
            flp.bottomMargin = getBottomSystemBarInsetPx(activity);
            sBannerHost.setLayoutParams(flp);
        }
    }

    private static void loadAdMobBannerOnUiThread(final Activity activity) {
        if (activity == null || !sAdMobInitialized || sBannerUnitId.isEmpty() || sAdMobBannerLoading) return;
        ensureBannerHostAttached(activity);
        destroyAdMobBannerViewOnly();

        sAdMobBannerLoading = true;
        sBannerDiag = "AdMob(Load)";
        emitDiagnostic();

        try {
            final AdView adView = new AdView(activity);
            adView.setAdUnitId(sBannerUnitId);

            DisplayMetrics dm = activity.getResources().getDisplayMetrics();
            int adWidthDp = Math.max(320, (int) (dm.widthPixels / Math.max(0.5f, dm.density)));
            AdSize adaptiveSize = AdSize.getCurrentOrientationAnchoredAdaptiveBannerAdSize(activity, adWidthDp);
            adView.setAdSize(adaptiveSize);

            adView.setAdListener(new AdListener() {
                @Override
                public void onAdLoaded() {
                    sMainHandler.post(() -> {
                        sAdMobBannerLoading = false;
                        sAdMobBannerRetryAttempt = 0;
                        sAdMobBannerLoaded = true;
                        String adapter = safeAdapterName(adView.getResponseInfo());
                        Log.i(TAG, "AdMob Banner loaded (adapter=" + adapter + ")");

                        if (sUnityBannerView != null) {
                            sUnityBannerView.setVisibility(View.GONE);
                        }
                        if (sBannerVisibleRequested && !sFullScreenShowing) {
                            adView.setVisibility(View.VISIBLE);
                            if (sBannerHost != null) sBannerHost.setVisibility(View.VISIBLE);
                            sBannerDiag = "AdMob";
                            emitBannerState(true, "admob");
                        } else {
                            adView.setVisibility(View.GONE);
                            sBannerDiag = "HIDDEN";
                        }
                        emitDiagnostic();
                    });
                }

                @Override
                public void onAdFailedToLoad(@NonNull LoadAdError error) {
                    sMainHandler.post(() -> {
                        sAdMobBannerLoading = false;
                        sAdMobBannerLoaded = false;
                        sBannerDiag = "AdMobErr_" + error.getCode();
                        Log.w(TAG, "AdMob Banner failed (code=" + error.getCode() + "): " + error.getMessage()
                                + " -> activating Unity Ads fallback");
                        adView.setVisibility(View.GONE);
                        emitDiagnostic();

                        Activity liveAct = getLiveActivity(activity);
                        if (sBannerVisibleRequested && !sFullScreenShowing && liveAct != null) {
                            showUnityFallbackBanner(liveAct, false);
                            long delay = getRetryDelayMs(sAdMobBannerRetryAttempt++);
                            sMainHandler.postDelayed(() -> {
                                Activity retryAct = getLiveActivity(null);
                                if (retryAct != null && sBannerVisibleRequested && !sFullScreenShowing && !sAdMobBannerLoaded) {
                                    loadAdMobBannerOnUiThread(retryAct);
                                }
                            }, delay);
                        }
                    });
                }
            });

            // CRITICAL: Attach AdView to live window BEFORE calling loadAd()!
            sAdMobBannerView = adView;
            adView.setVisibility(View.VISIBLE);
            sBannerHost.addView(adView, new FrameLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                    Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL));
            adView.loadAd(new AdRequest.Builder().build());
        } catch (Throwable t) {
            sAdMobBannerLoading = false;
            Log.w(TAG, "loadAdMobBannerOnUiThread exception: " + t.getMessage());
            showUnityFallbackBanner(activity, false);
        }
    }

    private static void showUnityFallbackBanner(final Activity activity, final boolean useSecondary) {
        if (activity == null || !sUnityInitialized || !sBannerVisibleRequested || sFullScreenShowing) return;

        if (sUnityBannerView != null && sUnityBannerLoaded) {
            ensureBannerHostAttached(activity);
            if (sAdMobBannerView != null) sAdMobBannerView.setVisibility(View.GONE);
            sUnityBannerView.setVisibility(View.VISIBLE);
            if (sBannerHost != null) sBannerHost.setVisibility(View.VISIBLE);
            sBannerDiag = "Unity";
            emitBannerState(true, "unity_fallback");
            emitDiagnostic();
            return;
        }
        if (sUnityBannerLoading) return;

        final String placement = resolvePlacement(sUnityBannerPrimary, sUnityBannerSecondary, useSecondary);
        if (placement.isEmpty()) return;

        ensureBannerHostAttached(activity);
        destroyUnityBannerViewOnly();
        sUnityBannerLoading = true;
        sBannerDiag = "Unity(Load)";
        emitDiagnostic();

        try {
            final BannerView view = new BannerView(activity, placement, new UnityBannerSize(320, 50));
            view.setListener(new BannerView.IListener() {
                @Override
                public void onBannerLoaded(BannerView bannerAdView) {
                    sMainHandler.post(() -> {
                        sUnityBannerLoading = false;
                        sUnityBannerRetryAttempt = 0;
                        sUnityBannerLoaded = true;
                        Log.i(TAG, "Unity Ads fallback Banner loaded: " + placement);

                        if (sBannerVisibleRequested && !sFullScreenShowing && !sAdMobBannerLoaded) {
                            if (sAdMobBannerView != null) sAdMobBannerView.setVisibility(View.GONE);
                            bannerAdView.setVisibility(View.VISIBLE);
                            if (sBannerHost != null) sBannerHost.setVisibility(View.VISIBLE);
                            sBannerDiag = "Unity";
                            emitBannerState(true, "unity_fallback");
                        } else {
                            bannerAdView.setVisibility(View.GONE);
                        }
                        emitDiagnostic();
                    });
                }

                @Override
                public void onBannerShown(BannerView bannerAdView) {}

                @Override
                public void onBannerClick(BannerView bannerAdView) {}

                @Override
                public void onBannerFailedToLoad(BannerView bannerAdView, BannerErrorInfo errorInfo) {
                    sMainHandler.post(() -> {
                        sUnityBannerLoading = false;
                        sUnityBannerLoaded = false;
                        String err = errorInfo != null ? safeStr(errorInfo.errorMessage) : "Unknown";
                        Log.w(TAG, "Unity Ads fallback Banner failed (" + placement + "): " + err);
                        destroyUnityBannerViewOnly();

                        if (sBannerVisibleRequested && !useSecondary && hasDistinctSecondary(sUnityBannerPrimary, sUnityBannerSecondary)) {
                            Log.i(TAG, "Trying secondary Unity Banner placement: " + sUnityBannerSecondary);
                            showUnityFallbackBanner(activity, true);
                            return;
                        }

                        sBannerDiag = "UnityErr";
                        emitBannerState(false, "");
                        emitDiagnostic();

                        if (sBannerVisibleRequested && !sAdMobBannerLoaded) {
                            long delay = getRetryDelayMs(sUnityBannerRetryAttempt++);
                            sMainHandler.postDelayed(() -> {
                                Activity retryAct = getLiveActivity(null);
                                if (retryAct != null && sBannerVisibleRequested && !sFullScreenShowing && !sAdMobBannerLoaded) {
                                    showUnityFallbackBanner(retryAct, false);
                                }
                            }, delay);
                        }
                    });
                }

                @Override
                public void onBannerLeftApplication(BannerView bannerAdView) {}
            });

            // CRITICAL: Attach Unity BannerView to live window BEFORE calling load()!
            sUnityBannerView = view;
            view.setVisibility(View.VISIBLE);
            sBannerHost.addView(view, new FrameLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                    Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL));
            view.load();
        } catch (Throwable t) {
            sUnityBannerLoading = false;
            Log.w(TAG, "showUnityFallbackBanner exception: " + t.getMessage());
        }
    }

    private static void destroyAdMobBannerViewOnly() {
        try {
            if (sAdMobBannerView != null) {
                ViewParent p = sAdMobBannerView.getParent();
                if (p instanceof ViewGroup) ((ViewGroup) p).removeView(sAdMobBannerView);
                sAdMobBannerView.destroy();
            }
        } catch (Throwable ignored) {}
        sAdMobBannerView = null;
        sAdMobBannerLoaded = false;
    }

    private static void destroyUnityBannerViewOnly() {
        try {
            if (sUnityBannerView != null) {
                ViewParent p = sUnityBannerView.getParent();
                if (p instanceof ViewGroup) ((ViewGroup) p).removeView(sUnityBannerView);
                sUnityBannerView.destroy();
            }
        } catch (Throwable ignored) {}
        sUnityBannerView = null;
        sUnityBannerLoaded = false;
    }

    // ==================== INTERSTITIAL (AdMob Primary -> Unity Ads Fallback) ====================

    public static void preloadInterstitial(final Activity activity) {
        if (activity != null) sActivityRef = new WeakReference<>(activity);
        Activity act = getLiveActivity(activity);
        if (act != null) preloadAdMobInterstitial(act);
        preloadUnityInterstitial(false);
    }

    private static void preloadAdMobInterstitial(final Activity activity) {
        if (activity == null || !sAdMobInitialized || sInterstitialUnitId.isEmpty()) return;
        sMainHandler.post(() -> {
            if (sAdMobInterstitial != null || sAdMobInterLoading) return;
            Activity act = getLiveActivity(activity);
            if (act == null) return;
            sAdMobInterLoading = true;
            try {
                InterstitialAd.load(act, sInterstitialUnitId, new AdRequest.Builder().build(),
                        new InterstitialAdLoadCallback() {
                            @Override
                            public void onAdLoaded(@NonNull InterstitialAd ad) {
                                sMainHandler.post(() -> {
                                    sAdMobInterLoading = false;
                                    sAdMobInterRetryAttempt = 0;
                                    sAdMobInterstitial = ad;
                                    Log.i(TAG, "AdMob Interstitial loaded (adapter=" + safeAdapterName(ad.getResponseInfo()) + ")");
                                    emitInterstitialState(true, "admob");
                                    emitDiagnostic();
                                });
                            }

                            @Override
                            public void onAdFailedToLoad(@NonNull LoadAdError error) {
                                sMainHandler.post(() -> {
                                    sAdMobInterLoading = false;
                                    sAdMobInterstitial = null;
                                    Log.w(TAG, "AdMob Interstitial failed (code=" + error.getCode() + "): " + error.getMessage());
                                    preloadUnityInterstitial(false);
                                    emitDiagnostic();
                                    long delay = getRetryDelayMs(sAdMobInterRetryAttempt++);
                                    sMainHandler.postDelayed(() -> {
                                        Activity retryAct = getLiveActivity(null);
                                        if (retryAct != null) preloadAdMobInterstitial(retryAct);
                                    }, delay);
                                });
                            }
                        });
            } catch (Throwable t) {
                sAdMobInterLoading = false;
                Log.w(TAG, "AdMob Interstitial load exception: " + t.getMessage());
                preloadUnityInterstitial(false);
            }
        });
    }

    private static void preloadUnityInterstitial(final boolean useSecondary) {
        if (!sUnityInitialized) return;
        sMainHandler.post(() -> {
            if (sUnityInterReady || sUnityInterLoading) return;
            final String placement = resolvePlacement(sUnityInterPrimary, sUnityInterSecondary, useSecondary);
            if (placement.isEmpty()) return;
            sUnityInterLoading = true;
            try {
                UnityAds.load(placement, new UnityAdsLoadOptions(), new IUnityAdsLoadListener() {
                    @Override
                    public void onUnityAdsAdLoaded(String placementId) {
                        sMainHandler.post(() -> {
                            sUnityInterLoading = false;
                            sUnityInterRetryAttempt = 0;
                            sUnityInterReady = true;
                            sUnityInterLoadedPlacement = placementId != null ? placementId : placement;
                            Log.i(TAG, "Unity Ads fallback Interstitial loaded: " + sUnityInterLoadedPlacement);
                            emitInterstitialState(true, "unity_fallback");
                            emitDiagnostic();
                        });
                    }

                    @Override
                    public void onUnityAdsFailedToLoad(String placementId, UnityAds.UnityAdsLoadError error, String message) {
                        sMainHandler.post(() -> {
                            sUnityInterLoading = false;
                            sUnityInterReady = false;
                            Log.w(TAG, "Unity Ads fallback Interstitial failed (" + placement + "): " + error + " - " + message);
                            if (!useSecondary && hasDistinctSecondary(sUnityInterPrimary, sUnityInterSecondary)) {
                                preloadUnityInterstitial(true);
                                return;
                            }
                            emitDiagnostic();
                            long delay = getRetryDelayMs(sUnityInterRetryAttempt++);
                            sMainHandler.postDelayed(() -> preloadUnityInterstitial(false), delay);
                        });
                    }
                });
            } catch (Throwable t) {
                sUnityInterLoading = false;
                Log.w(TAG, "Unity Interstitial load exception: " + t.getMessage());
            }
        });
    }

    public static void showInterstitial(final Activity activity) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        activity.runOnUiThread(() -> {
            if (sFullScreenShowing) {
                emitInterstitialResult("failed", "none", "already_showing");
                return;
            }
            if (sBannerHost != null) sBannerHost.setVisibility(View.GONE);

            InterstitialAd ad = sAdMobInterstitial;
            if (ad != null) {
                sAdMobInterstitial = null;
                sFullScreenShowing = true;
                ad.setFullScreenContentCallback(new FullScreenContentCallback() {
                    @Override
                    public void onAdShowedFullScreenContent() {
                        Log.i(TAG, "AdMob Interstitial showed.");
                        emitInterstitialResult("shown", "admob", "");
                    }

                    @Override
                    public void onAdDismissedFullScreenContent() {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            emitInterstitialResult("closed", "admob", "");
                            preloadInterstitial(activity);
                        });
                    }

                    @Override
                    public void onAdFailedToShowFullScreenContent(@NonNull AdError adError) {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            Log.w(TAG, "AdMob Interstitial show failed: " + adError.getMessage() + " -> trying Unity Ads fallback");
                            if (!tryShowUnityInterstitialOnUiThread(activity)) {
                                emitInterstitialResult("failed", "admob", adError.getMessage());
                                preloadInterstitial(activity);
                            }
                        });
                    }
                });
                ad.show(activity);
                return;
            }

            if (tryShowUnityInterstitialOnUiThread(activity)) {
                return;
            }

            emitInterstitialResult("failed", "none", "not_ready");
            preloadInterstitial(activity);
        });
    }

    private static boolean tryShowUnityInterstitialOnUiThread(final Activity activity) {
        if (activity == null || !sUnityInitialized || !sUnityInterReady) return false;
        final String placement = !sUnityInterLoadedPlacement.isEmpty() ? sUnityInterLoadedPlacement : sUnityInterPrimary;
        if (placement.isEmpty()) return false;

        sUnityInterReady = false;
        sFullScreenShowing = true;
        try {
            UnityAds.show(activity, placement, new UnityAdsShowOptions(), new IUnityAdsShowListener() {
                @Override
                public void onUnityAdsShowStart(String placementId) {
                    sMainHandler.post(() -> {
                        Log.i(TAG, "Unity Ads fallback Interstitial started: " + placementId);
                        emitInterstitialResult("shown", "unity_fallback", "");
                    });
                }

                @Override
                public void onUnityAdsShowClick(String placementId) {}

                @Override
                public void onUnityAdsShowComplete(String placementId, UnityAds.UnityAdsShowCompletionState state) {
                    sMainHandler.post(() -> {
                        sFullScreenShowing = false;
                        emitInterstitialResult("closed", "unity_fallback", "");
                        preloadInterstitial(activity);
                    });
                }

                @Override
                public void onUnityAdsShowFailure(String placementId, UnityAds.UnityAdsShowError error, String message) {
                    sMainHandler.post(() -> {
                        sFullScreenShowing = false;
                        Log.w(TAG, "Unity Ads fallback Interstitial show failed: " + error + " - " + message);
                        emitInterstitialResult("failed", "unity_fallback", String.valueOf(error));
                        preloadInterstitial(activity);
                    });
                }
            });
            return true;
        } catch (Throwable t) {
            sFullScreenShowing = false;
            Log.w(TAG, "Unity Interstitial show exception: " + t.getMessage());
            return false;
        }
    }

    // ==================== REWARDED (AdMob Primary -> Unity Ads Fallback) ====================

    public static void preloadRewarded(final Activity activity) {
        if (activity != null) sActivityRef = new WeakReference<>(activity);
        Activity act = getLiveActivity(activity);
        if (act != null) preloadAdMobRewarded(act);
        preloadUnityRewarded(false);
    }

    private static void preloadAdMobRewarded(final Activity activity) {
        if (activity == null || !sAdMobInitialized || sRewardedUnitId.isEmpty()) return;
        sMainHandler.post(() -> {
            if (sAdMobRewarded != null || sAdMobRewLoading) return;
            Activity act = getLiveActivity(activity);
            if (act == null) return;
            sAdMobRewLoading = true;
            try {
                RewardedAd.load(act, sRewardedUnitId, new AdRequest.Builder().build(),
                        new RewardedAdLoadCallback() {
                            @Override
                            public void onAdLoaded(@NonNull RewardedAd ad) {
                                sMainHandler.post(() -> {
                                    sAdMobRewLoading = false;
                                    sAdMobRewRetryAttempt = 0;
                                    sAdMobRewarded = ad;
                                    Log.i(TAG, "AdMob Rewarded loaded (adapter=" + safeAdapterName(ad.getResponseInfo()) + ")");
                                    emitRewardedState(true, "admob");
                                    emitDiagnostic();
                                });
                            }

                            @Override
                            public void onAdFailedToLoad(@NonNull LoadAdError error) {
                                sMainHandler.post(() -> {
                                    sAdMobRewLoading = false;
                                    sAdMobRewarded = null;
                                    Log.w(TAG, "AdMob Rewarded failed (code=" + error.getCode() + "): " + error.getMessage());
                                    preloadUnityRewarded(false);
                                    emitDiagnostic();
                                    long delay = getRetryDelayMs(sAdMobRewRetryAttempt++);
                                    sMainHandler.postDelayed(() -> {
                                        Activity retryAct = getLiveActivity(null);
                                        if (retryAct != null) preloadAdMobRewarded(retryAct);
                                    }, delay);
                                });
                            }
                        });
            } catch (Throwable t) {
                sAdMobRewLoading = false;
                Log.w(TAG, "AdMob Rewarded load exception: " + t.getMessage());
                preloadUnityRewarded(false);
            }
        });
    }

    private static void preloadUnityRewarded(final boolean useSecondary) {
        if (!sUnityInitialized) return;
        sMainHandler.post(() -> {
            if (sUnityRewReady || sUnityRewLoading) return;
            final String placement = resolvePlacement(sUnityRewPrimary, sUnityRewSecondary, useSecondary);
            if (placement.isEmpty()) return;
            sUnityRewLoading = true;
            try {
                UnityAds.load(placement, new UnityAdsLoadOptions(), new IUnityAdsLoadListener() {
                    @Override
                    public void onUnityAdsAdLoaded(String placementId) {
                        sMainHandler.post(() -> {
                            sUnityRewLoading = false;
                            sUnityRewRetryAttempt = 0;
                            sUnityRewReady = true;
                            sUnityRewLoadedPlacement = placementId != null ? placementId : placement;
                            Log.i(TAG, "Unity Ads fallback Rewarded loaded: " + sUnityRewLoadedPlacement);
                            emitRewardedState(true, "unity_fallback");
                            emitDiagnostic();
                        });
                    }

                    @Override
                    public void onUnityAdsFailedToLoad(String placementId, UnityAds.UnityAdsLoadError error, String message) {
                        sMainHandler.post(() -> {
                            sUnityRewLoading = false;
                            sUnityRewReady = false;
                            Log.w(TAG, "Unity Ads fallback Rewarded failed (" + placement + "): " + error + " - " + message);
                            if (!useSecondary && hasDistinctSecondary(sUnityRewPrimary, sUnityRewSecondary)) {
                                preloadUnityRewarded(true);
                                return;
                            }
                            emitDiagnostic();
                            long delay = getRetryDelayMs(sUnityRewRetryAttempt++);
                            sMainHandler.postDelayed(() -> preloadUnityRewarded(false), delay);
                        });
                    }
                });
            } catch (Throwable t) {
                sUnityRewLoading = false;
                Log.w(TAG, "Unity Rewarded load exception: " + t.getMessage());
            }
        });
    }

    public static void showRewarded(final Activity activity) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        activity.runOnUiThread(() -> {
            if (sFullScreenShowing) {
                emitRewardedResult(false, "none", "already_showing");
                return;
            }
            if (sBannerHost != null) sBannerHost.setVisibility(View.GONE);

            RewardedAd ad = sAdMobRewarded;
            if (ad != null) {
                sAdMobRewarded = null;
                sFullScreenShowing = true;
                sCurrentRewardEarned = false;

                ad.setFullScreenContentCallback(new FullScreenContentCallback() {
                    @Override
                    public void onAdShowedFullScreenContent() {
                        Log.i(TAG, "AdMob Rewarded showed.");
                        emitRewardedStarted("admob");
                    }

                    @Override
                    public void onAdDismissedFullScreenContent() {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            boolean earned = sCurrentRewardEarned;
                            sCurrentRewardEarned = false;
                            emitRewardedResult(earned, "admob", earned ? "" : "dismissed_early");
                            preloadRewarded(activity);
                        });
                    }

                    @Override
                    public void onAdFailedToShowFullScreenContent(@NonNull AdError adError) {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            sCurrentRewardEarned = false;
                            Log.w(TAG, "AdMob Rewarded show failed: " + adError.getMessage() + " -> trying Unity Ads fallback");
                            if (!tryShowUnityRewardedOnUiThread(activity)) {
                                emitRewardedResult(false, "admob", adError.getMessage());
                                preloadRewarded(activity);
                            }
                        });
                    }
                });

                ad.show(activity, rewardItem -> {
                    sCurrentRewardEarned = true;
                    Log.i(TAG, "AdMob Rewarded earned reward.");
                });
                return;
            }

            if (tryShowUnityRewardedOnUiThread(activity)) {
                return;
            }

            emitRewardedResult(false, "none", "not_ready");
            preloadRewarded(activity);
        });
    }

    private static boolean tryShowUnityRewardedOnUiThread(final Activity activity) {
        if (activity == null || !sUnityInitialized || !sUnityRewReady) return false;
        final String placement = !sUnityRewLoadedPlacement.isEmpty() ? sUnityRewLoadedPlacement : sUnityRewPrimary;
        if (placement.isEmpty()) return false;

        sUnityRewReady = false;
        sFullScreenShowing = true;
        try {
            UnityAds.show(activity, placement, new UnityAdsShowOptions(), new IUnityAdsShowListener() {
                @Override
                public void onUnityAdsShowStart(String placementId) {
                    sMainHandler.post(() -> {
                        Log.i(TAG, "Unity Ads fallback Rewarded started: " + placementId);
                        emitRewardedStarted("unity_fallback");
                    });
                }

                @Override
                public void onUnityAdsShowClick(String placementId) {}

                @Override
                public void onUnityAdsShowComplete(String placementId, UnityAds.UnityAdsShowCompletionState state) {
                    sMainHandler.post(() -> {
                        sFullScreenShowing = false;
                        boolean earned = (state == UnityAds.UnityAdsShowCompletionState.COMPLETED);
                        emitRewardedResult(earned, "unity_fallback", earned ? "" : "skipped");
                        preloadRewarded(activity);
                    });
                }

                @Override
                public void onUnityAdsShowFailure(String placementId, UnityAds.UnityAdsShowError error, String message) {
                    sMainHandler.post(() -> {
                        sFullScreenShowing = false;
                        Log.w(TAG, "Unity Ads fallback Rewarded show failed: " + error + " - " + message);
                        emitRewardedResult(false, "unity_fallback", String.valueOf(error));
                        preloadRewarded(activity);
                    });
                }
            });
            return true;
        } catch (Throwable t) {
            sFullScreenShowing = false;
            Log.w(TAG, "Unity Rewarded show exception: " + t.getMessage());
            return false;
        }
    }

    // ==================== HELPERS & EVENTS ====================

    private static int getBottomSystemBarInsetPx(final Activity activity) {
        try {
            View decor = activity.getWindow() != null ? activity.getWindow().getDecorView() : null;
            if (decor == null) return 0;
            WindowInsets insets = decor.getRootWindowInsets();
            if (insets == null) return 0;
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                Insets bars = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                return Math.max(0, bars.bottom);
            }
            @SuppressWarnings("deprecation")
            int legacyBottom = insets.getSystemWindowInsetBottom();
            return Math.max(0, legacyBottom);
        } catch (Throwable ignored) {
            return 0;
        }
    }

    private static String parseContentRating(String rating) {
        if (rating == null) return RequestConfiguration.MAX_AD_CONTENT_RATING_T;
        String upper = rating.trim().toUpperCase();
        if ("G".equals(upper)) return RequestConfiguration.MAX_AD_CONTENT_RATING_G;
        if ("PG".equals(upper)) return RequestConfiguration.MAX_AD_CONTENT_RATING_PG;
        if ("MA".equals(upper)) return RequestConfiguration.MAX_AD_CONTENT_RATING_MA;
        return RequestConfiguration.MAX_AD_CONTENT_RATING_T;
    }

    private static String resolvePlacement(String primary, String secondary, boolean useSecondary) {
        if (useSecondary && hasDistinctSecondary(primary, secondary)) {
            return secondary;
        }
        return !primary.isEmpty() ? primary : secondary;
    }

    private static boolean hasDistinctSecondary(String primary, String secondary) {
        return !secondary.isEmpty() && !secondary.equals(primary);
    }

    private static Activity getLiveActivity(Activity fallback) {
        Activity act = sActivityRef.get();
        if (act == null || act.isFinishing() || act.isDestroyed()) {
            act = fallback;
        }
        if (act == null || act.isFinishing() || act.isDestroyed()) {
            return null;
        }
        return act;
    }

    private static long getRetryDelayMs(int attempt) {
        int idx = Math.max(0, Math.min(attempt, RETRY_DELAYS_MS.length - 1));
        return RETRY_DELAYS_MS[idx];
    }

    private static String safeAdapterName(ResponseInfo info) {
        try {
            if (info != null && info.getMediationAdapterClassName() != null) {
                return info.getMediationAdapterClassName();
            }
        } catch (Throwable ignored) {}
        return "admob";
    }

    private static void emitConsentEvent(boolean canRequest, boolean privacyOptionsReq) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("canRequestAds", canRequest);
            obj.put("privacyOptionsRequired", privacyOptionsReq);
            sendUnity("OnSnackConsentResolved", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitSdkReady(String status, String details) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("status", safeStr(status));
            obj.put("details", safeStr(details));
            sendUnity("OnSnackAdsSdkReady", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitBannerState(boolean visible, String network) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("visible", visible);
            obj.put("network", safeStr(network));
            sendUnity("OnSnackBannerState", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitInterstitialState(boolean ready, String network) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("ready", ready);
            obj.put("network", safeStr(network));
            sendUnity("OnSnackInterstitialState", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitInterstitialResult(String phase, String network, String reason) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("phase", safeStr(phase));
            obj.put("network", safeStr(network));
            obj.put("reason", safeStr(reason));
            sendUnity("OnSnackInterstitialResult", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitRewardedState(boolean ready, String network) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("ready", ready);
            obj.put("network", safeStr(network));
            sendUnity("OnSnackRewardedState", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitRewardedStarted(String network) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("network", safeStr(network));
            sendUnity("OnSnackRewardedStarted", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitRewardedResult(boolean earned, String network, String reason) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("earned", earned);
            obj.put("network", safeStr(network));
            obj.put("reason", safeStr(reason));
            sendUnity("OnSnackRewardedResult", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void emitDiagnostic() {
        sendUnity("OnSnackAdDiagnostic", getDiagnosticsSummary());
    }

    private static void sendUnity(String method, String payload) {
        if (sCallbackObject == null || sCallbackObject.isEmpty()) return;
        try {
            UnityPlayer.UnitySendMessage(sCallbackObject, method, payload != null ? payload : "");
        } catch (Throwable t) {
            Log.w(TAG, "UnitySendMessage(" + method + ") warning: " + t.getMessage());
        }
    }

    private static String trimOrEmpty(String s) {
        return s == null ? "" : s.trim();
    }

    private static String safeStr(String s) {
        return s == null ? "" : s;
    }
}
