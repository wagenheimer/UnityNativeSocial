using NUnit.Framework;

using UnityEngine;

using Wagenheimer.NativeSocial.Editor;

namespace Wagenheimer.NativeSocial.Tests
{
    /// <summary>Setup Audit rules that used to raise false alarms, and the androidx.fragment auto-fix.</summary>
    public class AuditRulesTests
    {
        private AchievementTierMap _map;

        [SetUp]
        public void SetUp() => _map = ScriptableObject.CreateInstance<AchievementTierMap>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_map);

        [Test]
        public void ExplicitMode_AchievementNameAlone_IsEnoughForANonProgressAchievement()
        {
            _map.SteamDefaultUnlockMode = SteamUnlockMode.ExplicitAchievement;
            var entry = new AchievementTierEntry { SteamAchievement = "ACH_FIRST_WIN" };

            Assert.IsFalse(NativeSocialAudit.SteamNameMissing(_map, entry));
        }

        [Test]
        public void ExplicitMode_ProgressAchievementWithoutStat_IsMissing()
        {
            _map.SteamDefaultUnlockMode = SteamUnlockMode.ExplicitAchievement;
            var entry = new AchievementTierEntry { SteamAchievement = "ACH_100_WINS", IsIncremental = true, StepsToUnlock = 100 };

            Assert.IsTrue(NativeSocialAudit.SteamNameMissing(_map, entry));
        }

        [Test]
        public void StatThresholdMode_NeedsTheStat()
        {
            _map.SteamDefaultUnlockMode = SteamUnlockMode.StatThreshold;

            Assert.IsTrue(NativeSocialAudit.SteamNameMissing(_map, new AchievementTierEntry { SteamAchievement = "ACH_X" }));
            Assert.IsFalse(NativeSocialAudit.SteamNameMissing(_map, new AchievementTierEntry { SteamStat = "stat_wins" }));
        }

        [Test]
        public void FragmentPin_InsertsInsideTheResolverBlock()
        {
            const string template = "dependencies {\n    implementation fileTree(dir: 'libs')\n// Android Resolver Dependencies Start\n    implementation 'x:y:1'\n// Android Resolver Dependencies End\n}\n";

            var result = AndroidFragmentPin.Apply(template);

            StringAssert.Contains("// Android Resolver Dependencies Start\n    implementation 'androidx.fragment:fragment:" + AndroidFragmentPin.Version + "'", result);
        }

        [Test]
        public void FragmentPin_MovesAnExistingVersion_AndIsIdempotent()
        {
            const string template = "dependencies {\n    implementation 'androidx.fragment:fragment:1.1.0'\n}\n";

            var once = AndroidFragmentPin.Apply(template);

            StringAssert.Contains("androidx.fragment:fragment:" + AndroidFragmentPin.Version + "'", once);
            StringAssert.DoesNotContain("1.1.0", once);
            Assert.AreEqual(once, AndroidFragmentPin.Apply(once));
        }

        [Test]
        public void FragmentPin_WithoutDependencies_LeavesTheTextAlone()
        {
            Assert.AreEqual("android { }", AndroidFragmentPin.Apply("android { }"));
        }

        [TestCase("Trophy1_1", true)]
        [TestCase("grp.Trophy1_1", true)]
        [TestCase("santas.Trophy1_1", false)]
        [TestCase("grp.santas.Trophy1_1", false)]
        [TestCase("com.studio.game.first_win", false)]
        [TestCase("3fa85f64-5717-4562-b3fc-2c963f66afa6", false)]
        public void AppleId_WithoutAGamePrefix_IsFlaggedAsGeneric(string appleId, bool generic)
        {
            Assert.AreEqual(generic, NativeSocialAudit.LooksLikeGenericAppleId(appleId));
        }
    }
}
