using Sertz.Core.Save;
using Xunit;

namespace Sertz.Tests;

public sealed class SaveSchemaTests
{
    [Fact]
    public void SaveRoundTrip_PreservesDataAndDetectsTampering()
    {
        var payload = new SertzSavePayload
        {
            PlayerName = "하루",
            RunsCompleted = 2,
            BestWaveReached = 4,
            BossDioDefeated = true,
            UnlockedRelicIds = ["oath_crimson_circulation", "ancient_nameless_resonance"],
            ScreenShakeScale = 0.5,
            FlashIntensityScale = 0.4,
            HitstopEnabled = false,
        };

        string json = SertzSaveStore.SerializeWithIntegrity(payload);
        Assert.DoesNotContain("autoHunt", json);
        Assert.DoesNotContain("gacha", json);
        Assert.DoesNotContain("starforce", json);

        var ok = SertzSaveStore.DeserializeAndVerify(json);
        Assert.True(ok.Succeeded);
        Assert.False(ok.WasMigratedFromLegacy);
        Assert.True(ok.Payload!.BossDioDefeated);
        Assert.Equal(0.5, ok.Payload.ScreenShakeScale);

        // 변조된 세이브는 무결성 검증에서 거부된다
        string tampered = json.Replace("\"runsCompleted\": 2", "\"runsCompleted\": 999");
        var bad = SertzSaveStore.DeserializeAndVerify(tampered);
        Assert.False(bad.Succeeded);
        Assert.Contains("무결성", bad.ErrorReason);
    }

    [Fact]
    public void LegacyWebSave_MigratesSafelyAndDropsChoreFields()
    {
        const string legacyJson = """
        {
          "v": 4,
          "stage": "lilac",
          "lv": 27,
          "cleared": true,
          "storyChoices": { "three_people": "save" },
          "autoHunt": true,
          "gachaTickets": 99,
          "dailyChecked": "2026-12-13",
          "weaponStars": 17
        }
        """;

        var migrated = SertzSaveStore.DeserializeAndVerify(legacyJson);
        Assert.True(migrated.Succeeded);
        Assert.True(migrated.WasMigratedFromLegacy);
        Assert.True(migrated.Payload!.BossDioDefeated);
        Assert.Equal("save", migrated.Payload.StoryChoices["three_people"]);
    }

    [Fact]
    public void TrainingRecords_AreSeparateFromCampaigns_AndKeepOlderSavesReadable()
    {
        var training = new SertzSavePayload { BestWaveReached = 3 };
        string old = SertzSaveStore.SerializeWithIntegrity(training);
        Assert.DoesNotContain("trainingOnly", old);
        Assert.True(SertzSaveStore.DeserializeAndVerify(old).Payload!.IsTrainingRecord);
        var campaign = training with { CurrentChapterId = "lilac_world" };
        Assert.False(SertzSaveStore.DeserializeAndVerify(SertzSaveStore.SerializeWithIntegrity(campaign)).Payload!.IsTrainingRecord);
        var marked = campaign with { TrainingOnly = true };
        Assert.True(SertzSaveStore.DeserializeAndVerify(SertzSaveStore.SerializeWithIntegrity(marked)).Payload!.IsTrainingRecord);
    }

    [Fact]
    public void NewerSchema_IsDistinguishedFromDamageBeforeParsingThePayload()
    {
        var future = SertzSaveStore.DeserializeAndVerify("""{"schemaVersion":2,"payload":["future"]}""");
        Assert.False(future.Succeeded);
        Assert.True(future.NewerVersion);
        Assert.False(SertzSaveStore.DeserializeAndVerify("[]").NewerVersion);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"payload\":{},\"lv\":99}")]
    [InlineData("{\"checksumSha256\":\"missing\",\"stage\":\"village\"}")]
    [InlineData("null")]
    [InlineData("{\"lv\":\"invalid\"}")]
    [InlineData("{\"stage\":{},\"lv\":7}")]
    [InlineData("{\"lv\":9,\"exp\":null}")]
    [InlineData("{\"stage\":\"village\",\"gold\":[]}")]
    public void InvalidShape_FailsCleanlySoBackupCanLoad(string json)
    {
        Assert.False(SertzSaveStore.DeserializeAndVerify(json).Succeeded);
    }
}
