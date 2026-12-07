using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wagenheimer.NativeSocial
{
    /// <summary>
    /// Sign-in that a game cannot forget: <see cref="Initialize"/> starts it on iOS and Android, and
    /// <see cref="AutoConnect"/> joins an attempt that is still running instead of starting a second one, so games
    /// that also call AutoConnect themselves keep working unchanged.
    /// </summary>
    public static partial class NativeSocial
    {
        private const string AmazonAppstoreInstaller = "com.amazon.venezia";

        private static bool _autoConnectRunning;
        private static readonly List<Action<bool>> _autoConnectCallbacks = new List<Action<bool>>();

        /// <summary>
        /// One-liner social connector: Game Center on iOS (and on macOS when <paramref name="enablePlatformSocial"/>
        /// is true), Google Play Games on Android, no-op elsewhere. See <c>AutoConnectCore</c> for the per-platform
        /// details. <see cref="Initialize"/> already calls it on iOS and Android unless <c>autoConnect: false</c>; a
        /// call made while that attempt is running waits for it and gets the same result.
        /// </summary>
        /// <param name="enablePlatformSocial">
        /// Pass true to allow platform social services on desktop (e.g. <c>Config.Publisher == Publisher.MacAppStore</c>). On mobile platforms (Android/iOS), this is considered always true.
        /// </param>
        /// <param name="onComplete">Optional callback invoked with the final authentication outcome.</param>
        public static void AutoConnect(bool enablePlatformSocial = true, Action<bool> onComplete = null)
        {
            if (onComplete != null)
                _autoConnectCallbacks.Add(onComplete);

            if (_autoConnectRunning)
            {
                OnLog?.Invoke("[NativeSocial] AutoConnect: a sign-in started by Initialize is still running; waiting for its result.");
                return;
            }

            _autoConnectRunning = true;
            AutoConnectCore(enablePlatformSocial, FinishAutoConnect);
        }

        private static void FinishAutoConnect(bool success)
        {
            _autoConnectRunning = false;

            var callbacks = _autoConnectCallbacks.ToArray();
            _autoConnectCallbacks.Clear();
            foreach (var callback in callbacks)
            {
                try
                {
                    callback(success);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        private static void AutoConnectOnInitialize(bool autoConnect)
        {
#if UNITY_IOS || (UNITY_ANDROID && WAGENHEIMER_NATIVESOCIAL_GPGS)
            if (!autoConnect)
            {
                OnLog?.Invoke("[NativeSocial] Initialize: autoConnect is off; the game signs in itself with AutoConnect()/Authenticate().");
                return;
            }

#if UNITY_ANDROID
            var skipReason = AndroidAutoConnectSkipReason();
            if (skipReason != null)
            {
                Debug.Log($"[NativeSocial] Initialize: not signing in to Google Play Games ({skipReason}).");
                // Deliberate: the "sign-in was never attempted" warning would only point at a non-problem here.
                _warnedNoSignInAttempt = true;
                return;
            }
#endif

            Debug.Log("[NativeSocial] Initialize: signing in automatically (pass autoConnect: false to Initialize to do it yourself).");
            AutoConnect();
#endif
        }

#if UNITY_ANDROID && WAGENHEIMER_NATIVESOCIAL_GPGS
        /// <summary>
        /// Why this device should not get the Play Games sign-in: an Amazon Appstore install, or no usable Google
        /// Play Services (Fire tablets). Null means sign in. A failed check signs in, as before this existed.
        /// </summary>
        private static string AndroidAutoConnectSkipReason()
        {
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (ReadInstallerPackage(activity) == AmazonAppstoreInstaller)
                        return "installed from the Amazon Appstore";

                    using (var availabilityClass = new AndroidJavaClass("com.google.android.gms.common.GoogleApiAvailability"))
                    using (var availability = availabilityClass.CallStatic<AndroidJavaObject>("getInstance"))
                    {
                        var code = availability.Call<int>("isGooglePlayServicesAvailable", activity);
                        if (code != 0)
                            return $"Google Play Services unavailable, ConnectionResult {code}";
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[NativeSocial] Could not check the installer / Google Play Services ({e.Message}); signing in anyway.");
            }

            return null;
        }

        private static string ReadInstallerPackage(AndroidJavaObject activity)
        {
            try
            {
                using (var packageManager = activity.Call<AndroidJavaObject>("getPackageManager"))
                    return packageManager.Call<string>("getInstallerPackageName", activity.Call<string>("getPackageName"));
            }
            catch (Exception)
            {
                return null;
            }
        }
#endif
    }
}
