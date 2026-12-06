using System.IO;
using System.Linq;

using NUnit.Framework;

using UnityEngine;

using Wagenheimer.NativeSocial.Editor;

namespace Wagenheimer.NativeSocial.Tests
{
    /// <summary>Which icon file each achievement gets per store, and which stores a record receives.</summary>
    public class AchievementIconUploaderTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "nativesocial-icons-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_root, "GP"));
            Directory.CreateDirectory(Path.Combine(_root, "GC"));
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        private static AchievementTierMap Map(string google, string apple)
        {
            var map = ScriptableObject.CreateInstance<AchievementTierMap>();
            map.GooglePlayIconFolder = google;
            map.GameCenterIconFolder = apple;
            map.Entries.Add(new AchievementTierEntry { TrophyNumber = 1, Tier = 1, SteamAchievement = "ACH_FIRST_GIFT", NameTerm = "ach_first_gift" });
            map.Entries.Add(new AchievementTierEntry { TrophyNumber = 2, Tier = 1, NameTerm = "ach_halfway" });
            map.Entries.Add(new AchievementTierEntry { TrophyNumber = 3, Tier = 1 });
            return map;
        }

        private void Touch(string relative) => File.WriteAllBytes(Path.Combine(_root, relative), new byte[] { 1 });

        [TestCase("Android", new[] { "google_play" })]
        [TestCase("iOS", new[] { "game_center" })]
        [TestCase("Universal", new[] { "game_center" })]
        [TestCase("CrossPlatform", new[] { "google_play", "game_center" })]
        public void Stores_FollowTheRecordsPlatform(string platform, string[] expected) =>
            CollectionAssert.AreEqual(expected, AchievementIconUploader.StoresOf(platform).ToArray());

        [Test]
        public void Files_MatchBySteamNameNameTermOrKey_CaseInsensitive()
        {
            Touch("GP/ach_first_gift.PNG");
            Touch("GP/ACH_HALFWAY.png");
            Touch("GP/trophy3_1.jpg");

            var (uploads, missing) = AchievementIconUploader.Plan(Map("GP", ""), "Android", _root);

            CollectionAssert.IsEmpty(missing);
            CollectionAssert.AreEqual(new[] { "Trophy1_1", "Trophy2_1", "Trophy3_1" }, uploads.Select(u => u.Key).ToArray());
            Assert.IsTrue(uploads.All(u => u.Store == "google_play"));
        }

        [Test]
        public void AStoreWithoutAFolder_IsSkipped_AndMissingFilesAreListed()
        {
            Touch("GC/ach_first_gift.png");

            var (uploads, missing) = AchievementIconUploader.Plan(Map("", "GC"), "CrossPlatform", _root);

            Assert.AreEqual(1, uploads.Count);
            Assert.AreEqual("game_center", uploads[0].Store);
            CollectionAssert.AreEqual(new[] { "Trophy2_1 (game_center)", "Trophy3_1 (game_center)" }, missing);
        }

        [Test]
        public void HasFolders_IsFalseWhenNoneIsSet() =>
            Assert.IsFalse(AchievementIconUploader.HasFolders(Map(" ", "")));
    }
}
