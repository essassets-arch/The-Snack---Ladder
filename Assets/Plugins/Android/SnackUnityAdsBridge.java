package com.emperorsmartsolutions.snackandladder.ads;

import android.app.Activity;
import android.content.Context;
import android.graphics.Insets;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.widget.FrameLayout;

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

/**
 * Native Android UI-thread Unity Ads 4.22 fallback bridge for The Snack & Ladder Multiplayer.
 * - Executes all SDK init, load, show, and BannerView layout operations on Android's Main/UI Looper.
 * - Forwards Google UMP GDPR/privacy consent via MetaData + UnityAds.setUserConsent(granted).
 * - Supports primary Waterfall placements with optional secondary placement fallback.
 * - Applies Android Edge-to-Edge bottom WindowInsets so fallback banners stay cleanly above system nav bars.
 * - Retries failed Banner, Interstitial, and Rewarded loads with capped exponential backoff.
 */
public final class SnackUnityAdsBridge {
    private static final String TAG = "SnackAds";
    private static final Handler sMainHandler = new Handler(Looper.getMainLooper());
    private static final long[] RETRY_DELAYS_MS = new long[] { 5000L, 15000L, 30000L, 60000L };

    private static WeakReference<Activity> sActivityRef = new WeakReference<>(null);
    private static String sCallbackObject = "";
    private static String sGameId = "";
    private static boolean sTestMode = false;

    private static String sPrimaryBannerPlacement = "";
    private static String sSecondaryBannerPlacement = "";
    private static String sPrimaryInterstitialPlacement = "";
    private static String sSecondaryInterstitialPlacement = "";
    private static String sPrimaryRewardedPlacement = "";
    private static String sSecondaryRewardedPlacement = "";

    private static boolean sIsInitialized = false;
    private static boolean sIsInitializing = false;
    private static boolean sFullScreenShowing = false;

    private static boolean sInterstitialReady = false;
    private static boolean sInterstitialLoading = false;
    private static String sLoadedInterstitialPlacement = "";
    private static int sInterstitialRetryAttempt = 0;

    private static boolean sRewardedReady = false;
    private static boolean sRewardedLoading = false;
    private static String sLoadedRewardedPlacement = "";
    private static int sRewardedRetryAttempt = 0;

    private static boolean sBannerRequested = false;
    private static boolean sBannerLoaded = false;
    private static boolean sBannerLoading = false;
    private static int sBannerRetryAttempt = 0;
    private static BannerView sBannerView = null;
    private static FrameLayout sBannerContainer = null;

    private SnackUnityAdsBridge() {}

    public static void applyConsent(final Activity activity, final boolean granted) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        final Context appContext = activity.getApplicationContext();
        sMainHandler.post(() -> applyConsentOnUiThread(appContext, granted));
    }

    private static void applyConsentOnUiThread(final Context appContext, final boolean granted) {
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
            } catch (Throwable ignored) {
                // Optional newer API across Unity Ads 4.x minor versions
            }
            Log.i(TAG, "Unity Ads consent forwarded: granted=" + granted);
        } catch (Throwable t) {
            Log.w(TAG, "Unity Ads consent metadata warning: " + t.getMessage());
        }
    }

    public static void initialize(
            final Activity activity,
            final String callbackGameObject,
            final String gameId,
            final boolean testMode,
            final String bannerPlacement,
            final String secondaryBannerPlacement,
            final String interstitialPlacement,
            final String secondaryInterstitialPlacement,
            final String rewardedPlacement,
            final String secondaryRewardedPlacement) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        sCallbackObject = trimOrEmpty(callbackGameObject);
        sGameId = trimOrEmpty(gameId);
        sTestMode = testMode;

        sPrimaryBannerPlacement = trimOrEmpty(bannerPlacement);
        sSecondaryBannerPlacement = trimOrEmpty(secondaryBannerPlacement);
        sPrimaryInterstitialPlacement = trimOrEmpty(interstitialPlacement);
        sSecondaryInterstitialPlacement = trimOrEmpty(secondaryInterstitialPlacement);
        sPrimaryRewardedPlacement = trimOrEmpty(rewardedPlacement);
        sSecondaryRewardedPlacement = trimOrEmpty(secondaryRewardedPlacement);

        if (sGameId.isEmpty()) {
            Log.w(TAG, "Unity Ads fallback skipped: empty gameId.");
            return;
        }

        activity.runOnUiThread(() -> {
            if (sIsInitialized || UnityAds.isInitialized()) {
                onInitSuccess(activity);
                return;
            }
            if (sIsInitializing) return;
            sIsInitializing = true;

            try {
                Log.i(TAG, "Initializing Unity Ads fallback (gameId=" + sGameId
                        + ", testMode=" + sTestMode
                        + ", banner=" + sPrimaryBannerPlacement
                        + ", interstitial=" + sPrimaryInterstitialPlacement
                        + ", rewarded=" + sPrimaryRewardedPlacement + ")");

                UnityAds.initialize(
                        activity.getApplicationContext(),
                        sGameId,
                        sTestMode,
                        new IUnityAdsInitializationListener() {
                            @Override
                            public void onInitializationComplete() {
                                sMainHandler.post(() -> onInitSuccess(activity));
                            }

                            @Override
                            public void onInitializationFailed(UnityAds.UnityAdsInitializationError error, String message) {
                                sMainHandler.post(() -> {
                                    sIsInitializing = false;
                                    Log.w(TAG, "Unity Ads init failed: " + error + " - " + message);
                                    sendJsonEvent("OnUnityFallbackInitResult", "ok", false, "error", String.valueOf(error) + ": " + safeStr(message));
                                });
                            }
                        });
            } catch (Throwable t) {
                sIsInitializing = false;
                Log.w(TAG, "UnityAds.initialize exception: " + t.getMessage());
                sendJsonEvent("OnUnityFallbackInitResult", "ok", false, "error", safeStr(t.getMessage()));
            }
        });
    }

    private static void onInitSuccess(final Activity fallbackActivity) {
        sIsInitializing = false;
        sIsInitialized = true;
        Log.i(TAG, "Unity Ads fallback initialized successfully (gameId=" + sGameId + ", testMode=" + sTestMode + ")");
        sendJsonEvent("OnUnityFallbackInitResult", "ok", true, "error", "");
        loadInterstitial();
        loadRewarded();
        Activity act = getLiveActivity(fallbackActivity);
        if (act != null && sBannerRequested) {
            showBanner(act);
        }
    }

    public static boolean isInitialized() {
        return sIsInitialized;
    }

    public static boolean isInterstitialReady() {
        return sIsInitialized && sInterstitialReady && !sFullScreenShowing;
    }

    public static boolean isRewardedReady() {
        return sIsInitialized && sRewardedReady && !sFullScreenShowing;
    }

    public static boolean isBannerVisible() {
        return sBannerRequested && sBannerLoaded && sBannerContainer != null
                && sBannerContainer.getVisibility() == View.VISIBLE;
    }

    // ==================== INTERSTITIAL ====================

    public static void loadInterstitial() {
        sMainHandler.post(() -> loadInterstitialInternal(false));
    }

    private static void loadInterstitialInternal(final boolean useSecondary) {
        if (!sIsInitialized) return;
        if (sInterstitialReady || sInterstitialLoading) return;

        final String placement = resolvePlacement(sPrimaryInterstitialPlacement, sSecondaryInterstitialPlacement, useSecondary);
        if (placement.isEmpty()) return;

        sInterstitialLoading = true;
        try {
            UnityAds.load(placement, new UnityAdsLoadOptions(), new IUnityAdsLoadListener() {
                @Override
                public void onUnityAdsAdLoaded(String placementId) {
                    sMainHandler.post(() -> {
                        sInterstitialLoading = false;
                        sInterstitialRetryAttempt = 0;
                        sInterstitialReady = true;
                        sLoadedInterstitialPlacement = placementId != null ? placementId : placement;
                        Log.i(TAG, "Unity Ads fallback Interstitial loaded: " + sLoadedInterstitialPlacement);
                        sendJsonEvent("OnUnityInterstitialState", "ready", true, "placement", sLoadedInterstitialPlacement);
                    });
                }

                @Override
                public void onUnityAdsFailedToLoad(String placementId, UnityAds.UnityAdsLoadError error, String message) {
                    sMainHandler.post(() -> {
                        sInterstitialLoading = false;
                        sInterstitialReady = false;
                        Log.w(TAG, "Unity Ads fallback Interstitial failed (" + placement + "): " + error + " - " + message);

                        if (!useSecondary && hasDistinctSecondary(sPrimaryInterstitialPlacement, sSecondaryInterstitialPlacement)) {
                            Log.i(TAG, "Trying secondary Unity Interstitial placement: " + sSecondaryInterstitialPlacement);
                            loadInterstitialInternal(true);
                            return;
                        }

                        sendJsonEvent("OnUnityInterstitialState", "ready", false, "placement", placement);
                        long delay = getRetryDelayMs(sInterstitialRetryAttempt++);
                        sMainHandler.postDelayed(() -> loadInterstitialInternal(false), delay);
                    });
                }
            });
        } catch (Throwable t) {
            sInterstitialLoading = false;
            Log.w(TAG, "Unity Interstitial load exception: " + t.getMessage());
        }
    }

    public static boolean showInterstitial(final Activity activity) {
        if (activity == null) return false;
        sActivityRef = new WeakReference<>(activity);
        if (!sIsInitialized || !sInterstitialReady || sFullScreenShowing) {
            loadInterstitial();
            return false;
        }

        final String placement = !sLoadedInterstitialPlacement.isEmpty()
                ? sLoadedInterstitialPlacement
                : sPrimaryInterstitialPlacement;
        if (placement.isEmpty()) return false;

        sInterstitialReady = false;
        sFullScreenShowing = true;

        activity.runOnUiThread(() -> {
            try {
                UnityAds.show(activity, placement, new UnityAdsShowOptions(), new IUnityAdsShowListener() {
                    @Override
                    public void onUnityAdsShowStart(String placementId) {
                        Log.i(TAG, "Unity Ads fallback Interstitial started: " + placementId);
                    }

                    @Override
                    public void onUnityAdsShowClick(String placementId) {}

                    @Override
                    public void onUnityAdsShowComplete(String placementId, UnityAds.UnityAdsShowCompletionState state) {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            Log.i(TAG, "Unity Ads fallback Interstitial closed: " + placementId + " (" + state + ")");
                            sendJsonEvent("OnUnityInterstitialClosed", "shown", true, "placement", safeStr(placementId));
                            loadInterstitial();
                        });
                    }

                    @Override
                    public void onUnityAdsShowFailure(String placementId, UnityAds.UnityAdsShowError error, String message) {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            Log.w(TAG, "Unity Ads fallback Interstitial show failed (" + placementId + "): " + error + " - " + message);
                            sendJsonEvent("OnUnityInterstitialClosed", "shown", false, "placement", safeStr(placementId));
                            loadInterstitial();
                        });
                    }
                });
            } catch (Throwable t) {
                sFullScreenShowing = false;
                Log.w(TAG, "Unity Interstitial show exception: " + t.getMessage());
                sendJsonEvent("OnUnityInterstitialClosed", "shown", false, "placement", placement);
                loadInterstitial();
            }
        });
        return true;
    }

    // ==================== REWARDED ====================

    public static void loadRewarded() {
        sMainHandler.post(() -> loadRewardedInternal(false));
    }

    private static void loadRewardedInternal(final boolean useSecondary) {
        if (!sIsInitialized) return;
        if (sRewardedReady || sRewardedLoading) return;

        final String placement = resolvePlacement(sPrimaryRewardedPlacement, sSecondaryRewardedPlacement, useSecondary);
        if (placement.isEmpty()) return;

        sRewardedLoading = true;
        try {
            UnityAds.load(placement, new UnityAdsLoadOptions(), new IUnityAdsLoadListener() {
                @Override
                public void onUnityAdsAdLoaded(String placementId) {
                    sMainHandler.post(() -> {
                        sRewardedLoading = false;
                        sRewardedRetryAttempt = 0;
                        sRewardedReady = true;
                        sLoadedRewardedPlacement = placementId != null ? placementId : placement;
                        Log.i(TAG, "Unity Ads fallback Rewarded loaded: " + sLoadedRewardedPlacement);
                        sendJsonEvent("OnUnityRewardedState", "ready", true, "placement", sLoadedRewardedPlacement);
                    });
                }

                @Override
                public void onUnityAdsFailedToLoad(String placementId, UnityAds.UnityAdsLoadError error, String message) {
                    sMainHandler.post(() -> {
                        sRewardedLoading = false;
                        sRewardedReady = false;
                        Log.w(TAG, "Unity Ads fallback Rewarded failed (" + placement + "): " + error + " - " + message);

                        if (!useSecondary && hasDistinctSecondary(sPrimaryRewardedPlacement, sSecondaryRewardedPlacement)) {
                            Log.i(TAG, "Trying secondary Unity Rewarded placement: " + sSecondaryRewardedPlacement);
                            loadRewardedInternal(true);
                            return;
                        }

                        sendJsonEvent("OnUnityRewardedState", "ready", false, "placement", placement);
                        long delay = getRetryDelayMs(sRewardedRetryAttempt++);
                        sMainHandler.postDelayed(() -> loadRewardedInternal(false), delay);
                    });
                }
            });
        } catch (Throwable t) {
            sRewardedLoading = false;
            Log.w(TAG, "Unity Rewarded load exception: " + t.getMessage());
        }
    }

    public static boolean showRewarded(final Activity activity) {
        if (activity == null) return false;
        sActivityRef = new WeakReference<>(activity);
        if (!sIsInitialized || !sRewardedReady || sFullScreenShowing) {
            loadRewarded();
            return false;
        }

        final String placement = !sLoadedRewardedPlacement.isEmpty()
                ? sLoadedRewardedPlacement
                : sPrimaryRewardedPlacement;
        if (placement.isEmpty()) return false;

        sRewardedReady = false;
        sFullScreenShowing = true;

        activity.runOnUiThread(() -> {
            try {
                UnityAds.show(activity, placement, new UnityAdsShowOptions(), new IUnityAdsShowListener() {
                    @Override
                    public void onUnityAdsShowStart(String placementId) {
                        Log.i(TAG, "Unity Ads fallback Rewarded started: " + placementId);
                    }

                    @Override
                    public void onUnityAdsShowClick(String placementId) {}

                    @Override
                    public void onUnityAdsShowComplete(String placementId, UnityAds.UnityAdsShowCompletionState state) {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            boolean earned = (state == UnityAds.UnityAdsShowCompletionState.COMPLETED);
                            Log.i(TAG, "Unity Ads fallback Rewarded complete: " + placementId + " (earned=" + earned + ")");
                            sendJsonEvent("OnUnityRewardedResult", "earned", earned, "placement", safeStr(placementId));
                            loadRewarded();
                        });
                    }

                    @Override
                    public void onUnityAdsShowFailure(String placementId, UnityAds.UnityAdsShowError error, String message) {
                        sMainHandler.post(() -> {
                            sFullScreenShowing = false;
                            Log.w(TAG, "Unity Ads fallback Rewarded show failed (" + placementId + "): " + error + " - " + message);
                            sendJsonEvent("OnUnityRewardedResult", "earned", false, "placement", safeStr(placementId));
                            loadRewarded();
                        });
                    }
                });
            } catch (Throwable t) {
                sFullScreenShowing = false;
                Log.w(TAG, "Unity Rewarded show exception: " + t.getMessage());
                sendJsonEvent("OnUnityRewardedResult", "earned", false, "placement", placement);
                loadRewarded();
            }
        });
        return true;
    }

    // ==================== BANNER (SAFE EDGE-TO-EDGE BOTTOM MARGIN + RETRY) ====================

    public static void showBanner(final Activity activity) {
        if (activity == null) return;
        sActivityRef = new WeakReference<>(activity);
        sBannerRequested = true;
        if (!sIsInitialized || sFullScreenShowing) return;

        activity.runOnUiThread(() -> showBannerOnUiThread(activity, false));
    }

    private static void showBannerOnUiThread(final Activity activity, final boolean useSecondary) {
        if (!sBannerRequested || sFullScreenShowing || !sIsInitialized) return;
        Activity act = getLiveActivity(activity);
        if (act == null) return;

        if (sBannerView != null && sBannerLoaded) {
            attachAndShowBannerView(act, sBannerView);
            return;
        }
        if (sBannerLoading) return;

        final String placement = resolvePlacement(sPrimaryBannerPlacement, sSecondaryBannerPlacement, useSecondary);
        if (placement.isEmpty()) return;

        destroyBannerViewOnly();
        sBannerLoading = true;
        try {
            final BannerView view = new BannerView(act, placement, new UnityBannerSize(320, 50));
            sBannerView = view;
            view.setListener(new BannerView.IListener() {
                @Override
                public void onBannerLoaded(BannerView bannerAdView) {
                    sMainHandler.post(() -> {
                        sBannerLoading = false;
                        sBannerRetryAttempt = 0;
                        sBannerLoaded = true;
                        Log.i(TAG, "Unity Ads fallback Banner loaded: " + placement);
                        Activity liveAct = getLiveActivity(act);
                        if (sBannerRequested && !sFullScreenShowing && liveAct != null) {
                            attachAndShowBannerView(liveAct, bannerAdView);
                            sendJsonEvent("OnUnityBannerState", "visible", true, "placement", placement);
                        } else if (sBannerContainer != null) {
                            sBannerContainer.setVisibility(View.GONE);
                        }
                    });
                }

                @Override
                public void onBannerShown(BannerView bannerAdView) {}

                @Override
                public void onBannerClick(BannerView bannerAdView) {}

                @Override
                public void onBannerFailedToLoad(BannerView bannerAdView, BannerErrorInfo errorInfo) {
                    sMainHandler.post(() -> {
                        sBannerLoading = false;
                        sBannerLoaded = false;
                        String errMsg = errorInfo != null ? safeStr(errorInfo.errorMessage) : "Unknown banner error";
                        Log.w(TAG, "Unity Ads fallback Banner failed (" + placement + "): " + errMsg);
                        destroyBannerViewOnly();

                        if (sBannerRequested && !useSecondary && hasDistinctSecondary(sPrimaryBannerPlacement, sSecondaryBannerPlacement)) {
                            Log.i(TAG, "Trying secondary Unity Banner placement: " + sSecondaryBannerPlacement);
                            showBannerOnUiThread(act, true);
                            return;
                        }

                        sendJsonEvent("OnUnityBannerState", "visible", false, "placement", placement);
                        if (sBannerRequested) {
                            long delay = getRetryDelayMs(sBannerRetryAttempt++);
                            sMainHandler.postDelayed(() -> {
                                Activity retryAct = getLiveActivity(null);
                                if (retryAct != null && sBannerRequested) {
                                    showBannerOnUiThread(retryAct, false);
                                }
                            }, delay);
                        }
                    });
                }

                @Override
                public void onBannerLeftApplication(BannerView bannerAdView) {}
            });
            view.load();
        } catch (Throwable t) {
            sBannerLoading = false;
            Log.w(TAG, "Unity Banner creation exception: " + t.getMessage());
        }
    }

    private static void attachAndShowBannerView(final Activity activity, final BannerView bannerView) {
        if (activity == null || bannerView == null) return;
        try {
            int bottomInsetPx = getBottomSystemBarInsetPx(activity);
            if (sBannerContainer == null) {
                sBannerContainer = new FrameLayout(activity);
                FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(
                        ViewGroup.LayoutParams.WRAP_CONTENT,
                        ViewGroup.LayoutParams.WRAP_CONTENT,
                        Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
                lp.bottomMargin = bottomInsetPx;
                activity.addContentView(sBannerContainer, lp);
            } else {
                ViewGroup.LayoutParams rawLp = sBannerContainer.getLayoutParams();
                if (rawLp instanceof FrameLayout.LayoutParams) {
                    FrameLayout.LayoutParams flp = (FrameLayout.LayoutParams) rawLp;
                    flp.gravity = Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL;
                    flp.bottomMargin = bottomInsetPx;
                    sBannerContainer.setLayoutParams(flp);
                }
            }

            if (bannerView.getParent() instanceof ViewGroup) {
                ((ViewGroup) bannerView.getParent()).removeView(bannerView);
            }
            sBannerContainer.removeAllViews();
            sBannerContainer.addView(bannerView);
            sBannerContainer.setVisibility(View.VISIBLE);
        } catch (Throwable t) {
            Log.w(TAG, "Unity Banner attach warning: " + t.getMessage());
        }
    }

    public static void hideBanner(final Activity activity) {
        sBannerRequested = false;
        sMainHandler.post(() -> {
            try {
                if (sBannerContainer != null) {
                    sBannerContainer.setVisibility(View.GONE);
                }
            } catch (Throwable t) {
                Log.w(TAG, "Unity Banner hide warning: " + t.getMessage());
            }
            sendJsonEvent("OnUnityBannerState", "visible", false, "placement", "");
        });
    }

    public static void destroyBanner(final Activity activity) {
        sBannerRequested = false;
        sBannerLoading = false;
        sBannerLoaded = false;
        sMainHandler.post(() -> {
            destroyBannerViewOnly();
            if (sBannerContainer != null) {
                sBannerContainer.setVisibility(View.GONE);
            }
        });
    }

    private static void destroyBannerViewOnly() {
        try {
            if (sBannerContainer != null) {
                sBannerContainer.removeAllViews();
            }
            if (sBannerView != null) {
                sBannerView.destroy();
                sBannerView = null;
            }
            sBannerLoaded = false;
        } catch (Throwable t) {
            Log.w(TAG, "Unity Banner destroy warning: " + t.getMessage());
        }
    }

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

    private static void sendJsonEvent(String methodName, String boolKey, boolean boolVal, String strKey, String strVal) {
        if (sCallbackObject.isEmpty()) return;
        try {
            JSONObject obj = new JSONObject();
            obj.put(boolKey, boolVal);
            obj.put(strKey, safeStr(strVal));
            UnityPlayer.UnitySendMessage(sCallbackObject, methodName, obj.toString());
        } catch (Throwable t) {
            Log.w(TAG, "UnitySendMessage(" + methodName + ") warning: " + t.getMessage());
        }
    }

    private static String trimOrEmpty(String s) {
        return s == null ? "" : s.trim();
    }

    private static String safeStr(String s) {
        return s == null ? "" : s;
    }
}
