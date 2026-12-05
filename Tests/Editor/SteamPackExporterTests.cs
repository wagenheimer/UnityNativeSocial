using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using UnityEngine;

using Wagenheimer.NativeSocial.Editor;

namespace Wagenheimer.NativeSocial.Tests
{
    /// <summary>
    /// The Steam pack's localization CSV: Steam's language column codes and the <c>{0}</c> target placeholder.
    /// No I2 term is used, so the literal texts are exported for every language whether or not I2 is installed.
    /// </summary>
    public class SteamPackExporterTests
    {
        private AchievementTierMap _map;

        [SetUp]
        public void SetUp() => _map = ScriptableObject.CreateInstance<AchievementTierMap>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_map);

        [TestCase("Portuguese", "pt", "brazilian")]
        [TestCase("Portuguese", "pt-BR", "brazilian")]
        [TestCase("Portuguese (Brazil)", null, "brazilian")]
        [TestCase("Portuguese", null, "brazilian")]
        [TestCase("Portuguese", "pt-PT", "portuguese")]
        [TestCase("Portuguese (Portugal)", null, "portuguese")]
        [TestCase("Spanish", "es", "spanish")]
        [TestCase("Spanish", "es-419", "latam")]
        [TestCase("Spanish (Latin America)", null, "latam")]
        [TestCase("Korean", "ko", "koreana")]
        [TestCase("Chinese (Simplified)", "zh-CN", "schinese")]
        [TestCase("Chinese (Traditional)", "zh-TW", "tchinese")]
        [TestCase("Chinese", "zh_TW", "tchinese")]
        [TestCase("English", "en", "english")]
        [TestCase("Ukrainian", "uk", "ukrainian")]
        public void SteamLanguageCode_MapsToSteamApiCode(string language, string i2Code, string expected)
        {
            Assert.AreEqual(expected, SteamPackExporter.SteamLanguageCode(language, i2Code));
        }

        [Test]
        public void SteamLanguageCode_IsNull_ForALanguageSteamDoesNotKnow()
        {
            Assert.IsNull(SteamPackExporter.SteamLanguageCode("Klingon", "tlh"));
        }

        [Test]
        public void BuildLanguageColumns_SkipsUnknownLanguagesAndDuplicateSteamCodes()
        {
            var codes = new Dictionary<string, string> { { "English", "en" }, { "Portuguese", "pt" }, { "Português", "pt-BR" } };

            var columns = SteamPackExporter.BuildLanguageColumns(
                new List<string> { "English", "Portuguese", "Klingon", "Português" },
                language => codes.TryGetValue(language, out var code) ? code : null,
                out var skipped);

            CollectionAssert.AreEqual(new[] { "english", "brazilian" }, columns.Select(column => column.SteamCode).ToArray());
            CollectionAssert.AreEqual(new[] { "Klingon", "Português" }, skipped);
        }

        [Test]
        public void FillTarget_ReplacesThePlaceholderWithTheTierTarget()
        {
            var entry = new AchievementTierEntry { StepsToUnlock = 250 };

            Assert.AreEqual("Clear 250 snow blocks.", SteamPackExporter.FillTarget("Clear {0} snow blocks.", entry));
        }

        [Test]
        public void FillTarget_LeavesTheTextAlone_WithoutATarget()
        {
            var entry = new AchievementTierEntry { StepsToUnlock = 0 };

            Assert.AreEqual("Clear {0} snow blocks.", SteamPackExporter.FillTarget("Clear {0} snow blocks.", entry));
            Assert.AreEqual("Win a level.", SteamPackExporter.FillTarget("Win a level.", new AchievementTierEntry { StepsToUnlock = 5 }));
        }

        [Test]
        public void BuildLocalization_WritesTheTargetInEveryLanguageAndBrazilianColumn()
        {
            var entry = new AchievementTierEntry
            {
                TrophyNumber = 3, Tier = 1, SteamAchievement = "SNOW_1", SteamStat = "snow", StepsToUnlock = 250,
                DisplayName = "Snow Plow", EarnedDescription = "Clear {0} snow blocks."
            };
            _map.Entries.Add(entry);
            var columns = new List<SteamPackExporter.LanguageColumn>
            {
                new SteamPackExporter.LanguageColumn { Language = "English", SteamCode = "english" },
                new SteamPackExporter.LanguageColumn { Language = "Portuguese", SteamCode = SteamPackExporter.SteamLanguageCode("Portuguese", "pt") },
            };

            var lines = SteamPackExporter.BuildLocalization(_map, _map.Entries, columns)
                .Split(new[] { '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries);

            Assert.AreEqual("api_name,field,english,brazilian", lines[0]);
            Assert.AreEqual("SNOW_1,description,Clear 250 snow blocks.,Clear 250 snow blocks.", lines[2]);
            StringAssert.DoesNotContain("{0}", string.Join("\n", lines));
            StringAssert.Contains(",250", SteamPackExporter.BuildDefinitions(_map.Entries));
        }
    }
}
