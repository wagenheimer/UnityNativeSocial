using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Wagenheimer.NativeSocial
{
    /// <summary>
    /// C# side of <c>Plugins/Apple/NativeSocialGameKit.mm</c>. Replaces <c>UnityEngine.Social</c> on Apple platforms,
    /// whose Game Center implementation Unity 6000.7 removed. Does nothing in the Editor and on other platforms.
    /// </summary>
    internal static class AppleGameCenter
    {
        internal static string PlayerId { get; private set; } = string.Empty;
        internal static string PlayerName { get; private set; } = string.Empty;

#if !UNITY_EDITOR && (UNITY_IOS || UNITY_STANDALONE_OSX)
#if UNITY_IOS
        private const string Library = "__Internal";
#else
        private const string Library = "NativeSocialGameKit";
#endif

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void NativeCallback(int request, int success, IntPtr payload);

        [DllImport(Library)] private static extern int NSGK_IsAuthenticated();
        [DllImport(Library)] private static extern void NSGK_Authenticate(int request, NativeCallback callback);
        [DllImport(Library)] private static extern void NSGK_ReportAchievement(string identifier, double percent, int request, NativeCallback callback);
        [DllImport(Library)] private static extern void NSGK_SubmitScore(string leaderboard, long score, int request, NativeCallback callback);
        [DllImport(Library)] private static extern void NSGK_ShowDashboard(int leaderboards);

        // The native side calls back on the main thread, so no locking is needed.
        private static readonly Dictionary<int, Action<bool, string>> Pending = new Dictionary<int, Action<bool, string>>();
        private static readonly NativeCallback Callback = OnNativeReply;
        private static int _lastRequest;

        internal static bool IsAuthenticated => NSGK_IsAuthenticated() != 0;

        internal static void Authenticate(Action<bool, string> callback) =>
            NSGK_Authenticate(Track((success, payload) =>
            {
                if (success)
                {
                    var parts = payload.Split(new[] { '\t' }, 2);
                    PlayerId = parts[0];
                    PlayerName = parts.Length > 1 ? parts[1] : string.Empty;
                }

                callback(success, success ? null : payload);
            }), Callback);

        internal static void ReportAchievement(string identifier, double percent, Action<bool, string> callback) =>
            NSGK_ReportAchievement(identifier, percent, Track(callback), Callback);

        internal static void SubmitScore(string leaderboard, long score, Action<bool, string> callback) =>
            NSGK_SubmitScore(leaderboard, score, Track(callback), Callback);

        internal static void ShowAchievements() => NSGK_ShowDashboard(0);

        internal static void ShowLeaderboards() => NSGK_ShowDashboard(1);

        private static int Track(Action<bool, string> callback)
        {
            Pending[++_lastRequest] = callback;
            return _lastRequest;
        }

        [AOT.MonoPInvokeCallback(typeof(NativeCallback))]
        private static void OnNativeReply(int request, int success, IntPtr payload)
        {
            try
            {
                if (!Pending.TryGetValue(request, out var callback)) return;
                Pending.Remove(request);
                callback(success != 0, PtrToUtf8(payload));
            }
            catch (Exception ex)
            {
                // An exception must never cross back into native code.
                UnityEngine.Debug.LogException(ex);
            }
        }

        private static string PtrToUtf8(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero) return string.Empty;
            var length = 0;
            while (Marshal.ReadByte(pointer, length) != 0) length++;
            var bytes = new byte[length];
            Marshal.Copy(pointer, bytes, 0, length);
            return System.Text.Encoding.UTF8.GetString(bytes);
        }
#else
        internal static bool IsAuthenticated => false;

        internal static void Authenticate(Action<bool, string> callback) => callback(false, "Game Center is not available here.");

        internal static void ReportAchievement(string identifier, double percent, Action<bool, string> callback) =>
            callback(false, "Game Center is not available here.");

        internal static void SubmitScore(string leaderboard, long score, Action<bool, string> callback) =>
            callback(false, "Game Center is not available here.");

        internal static void ShowAchievements() { }

        internal static void ShowLeaderboards() { }
#endif
    }
}
