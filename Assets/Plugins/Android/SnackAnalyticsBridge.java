package com.emperorsmartsolutions.snackandladder.analytics;

import android.app.Activity;
import android.os.Bundle;
import android.util.Log;

import com.google.firebase.analytics.FirebaseAnalytics;
import com.google.firebase.analytics.FirebaseAnalytics.ConsentStatus;
import com.google.firebase.analytics.FirebaseAnalytics.ConsentType;

import org.json.JSONObject;

import java.util.EnumMap;
import java.util.Iterator;
import java.util.Map;

/**
 * Lightweight native bridge between The Snack & Ladder Multiplayer (Unity C#) and
 * Google Analytics for Firebase (GA4) via firebase-bom:35.3.0.
 *
 * Enforces Consent Mode v2 privacy-first gating: AndroidManifest disables analytics
 * collection by default until setConsent(..., true, ...) is explicitly invoked after
 * Google UMP consent checks pass.
 */
public final class SnackAnalyticsBridge {
    private static final String TAG = "SnackAnalytics";
    private static final int MAX_PARAMS = 25;
    private static final int MAX_STRING_LEN = 100;

    // Defense-in-depth native consent gate; remains false until setConsent(..., true, ...) runs.
    private static volatile boolean sAnalyticsConsentGranted = false;

    private SnackAnalyticsBridge() {}

    public static void setConsent(
            final Activity activity,
            final boolean analyticsGranted,
            final boolean adsGranted,
            final boolean adPersonalizationGranted) {
        sAnalyticsConsentGranted = analyticsGranted;
        if (activity == null) return;
        activity.runOnUiThread(() -> {
            try {
                FirebaseAnalytics fa = FirebaseAnalytics.getInstance(activity.getApplicationContext());
                Map<ConsentType, ConsentStatus> consentMap = new EnumMap<>(ConsentType.class);
                consentMap.put(ConsentType.ANALYTICS_STORAGE,
                        analyticsGranted ? ConsentStatus.GRANTED : ConsentStatus.DENIED);
                consentMap.put(ConsentType.AD_STORAGE,
                        adsGranted ? ConsentStatus.GRANTED : ConsentStatus.DENIED);
                consentMap.put(ConsentType.AD_USER_DATA,
                        adsGranted ? ConsentStatus.GRANTED : ConsentStatus.DENIED);
                consentMap.put(ConsentType.AD_PERSONALIZATION,
                        adPersonalizationGranted ? ConsentStatus.GRANTED : ConsentStatus.DENIED);
                fa.setConsent(consentMap);
                fa.setAnalyticsCollectionEnabled(analyticsGranted);
            } catch (Throwable t) {
                Log.w(TAG, "setConsent failed: " + t.getMessage());
            }
        });
    }

    /**
     * Clears buffered on-device Firebase Analytics data and rotates the app instance ID
     * when analytics consent is withdrawn.
     */
    public static void resetAnalyticsData(final Activity activity) {
        if (activity == null) return;
        activity.runOnUiThread(() -> {
            try {
                FirebaseAnalytics.getInstance(activity.getApplicationContext()).resetAnalyticsData();
            } catch (Throwable t) {
                Log.w(TAG, "resetAnalyticsData failed: " + t.getMessage());
            }
        });
    }

    public static void logEvent(final Activity activity, final String eventName, final String paramsJson) {
        if (!sAnalyticsConsentGranted || activity == null || eventName == null || eventName.trim().isEmpty()) {
            return;
        }
        activity.runOnUiThread(() -> {
            if (!sAnalyticsConsentGranted) return;
            try {
                FirebaseAnalytics fa = FirebaseAnalytics.getInstance(activity.getApplicationContext());
                Bundle bundle = new Bundle();
                if (paramsJson != null && !paramsJson.trim().isEmpty()) {
                    JSONObject obj = new JSONObject(paramsJson);
                    Iterator<String> keys = obj.keys();
                    int count = 0;
                    while (keys.hasNext() && count < MAX_PARAMS) {
                        String key = keys.next();
                        if (key == null || key.isEmpty()) continue;
                        Object val = obj.opt(key);
                        if (val == null || val == JSONObject.NULL) continue;

                        if (val instanceof Boolean) {
                            bundle.putLong(key, ((Boolean) val) ? 1L : 0L);
                        } else if (val instanceof Integer || val instanceof Long) {
                            bundle.putLong(key, ((Number) val).longValue());
                        } else if (val instanceof Double || val instanceof Float) {
                            bundle.putDouble(key, ((Number) val).doubleValue());
                        } else {
                            String str = String.valueOf(val);
                            if (str.length() > MAX_STRING_LEN) {
                                str = str.substring(0, MAX_STRING_LEN);
                            }
                            bundle.putString(key, str);
                        }
                        count++;
                    }
                }
                fa.logEvent(eventName.trim(), bundle);
            } catch (Throwable t) {
                Log.w(TAG, "logEvent failed (" + eventName + "): " + t.getMessage());
            }
        });
    }

    public static void setUserProperty(final Activity activity, final String name, final String value) {
        if (!sAnalyticsConsentGranted || activity == null || name == null || name.trim().isEmpty()) {
            return;
        }
        activity.runOnUiThread(() -> {
            if (!sAnalyticsConsentGranted) return;
            try {
                String safeVal = value;
                if (safeVal != null && safeVal.length() > 36) {
                    safeVal = safeVal.substring(0, 36);
                }
                FirebaseAnalytics.getInstance(activity.getApplicationContext())
                        .setUserProperty(name.trim(), safeVal);
            } catch (Throwable t) {
                Log.w(TAG, "setUserProperty failed: " + t.getMessage());
            }
        });
    }
}
