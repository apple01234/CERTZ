using Sertz.Core.Narrative;
using Xunit;

namespace Sertz.Tests;

public sealed class Live2DProfileTests
{
    [Theory]
    [InlineData("lilac", "res://assets/live2d/lilac/lilac.model3.json")]
    [InlineData("vellica", "res://assets/live2d/vellica/vellica.model3.json")]
    [InlineData("lucy", "res://assets/live2d/lucy/lucy.model3.json")]
    [InlineData("scarlet", "res://assets/live2d/scarlet/scarlet.model3.json")]
    [InlineData("haru", "res://assets/live2d/haru/haru.model3.json")]
    public void FiveCastProfiles_HaveValidSpecsAndModelPaths(string id, string expectedModelPath)
    {
        var spec = Live2DProfileCatalog.For(id);

        Assert.Equal(id, spec.Id);
        Assert.Equal(expectedModelPath, spec.ModelPath);
        Assert.True(spec.BreathSpeed > 0f);
        Assert.True(spec.RhythmTempo > 0f);
        Assert.True(spec.RhythmAmplitude > 0f);
        Assert.True(spec.BlinkMinSeconds > 0f && spec.BlinkMaxSeconds > spec.BlinkMinSeconds);
        Assert.Equal(6, spec.RimHex.Length);
    }

    [Fact]
    public void UnknownId_FallsBackToLilacProfile()
    {
        var fallback = Live2DProfileCatalog.For("unknown_character");
        Assert.Equal("lilac", fallback.Id);
        Assert.Equal(5, Live2DProfileCatalog.All.Count);
    }

    [Theory]
    [InlineData("설마 여기가 그 차원문이야?!", Live2DReaction.Surprise)]
    [InlineData("함께해 줘서 정말 고마워♪", Live2DReaction.Happy)]
    [InlineData("미안해… 더 빨리 왔어야 했는데.", Live2DReaction.Sad)]
    [InlineData("서약을 지키기 위해 지금 간다!", Live2DReaction.Focus)]
    [InlineData("카피할 수 있다면…… 해 보겠습니다.", Live2DReaction.Focus)]
    [InlineData("그건 이제…… 나도 막을 수 없어.", Live2DReaction.Sad)]
    [InlineData("그러다 너까지 어둠에 잠식될 수도 있어!", Live2DReaction.Surprise)]
    [InlineData("라일락 월드와 그랜드 플레닛 사이의 게이트를 열겠어.", Live2DReaction.Focus)]
    [InlineData("나는 네가 누군가를 살리는 사람이 되었으면 좋겠어.", Live2DReaction.Happy)]
    [InlineData("오늘은 바람이 잔잔하네.", Live2DReaction.Talk)]
    [InlineData("", Live2DReaction.Talk)]
    public void InferFromDialogue_DetectsExpectedReaction(string line, Live2DReaction expected)
    {
        Assert.Equal(expected, Live2DProfileCatalog.InferFromDialogue(line));
    }

    [Fact]
    public void EveryReaction_MapsToNonEmptyMotionGroupAndExpressionId()
    {
        foreach (var reaction in Enum.GetValues<Live2DReaction>())
        {
            string motion = Live2DProfileCatalog.MotionGroupFor(reaction);
            string expr = Live2DProfileCatalog.ExpressionIdFor(reaction);

            Assert.False(string.IsNullOrWhiteSpace(motion));
            Assert.StartsWith("exp_", expr);
        }
    }

    [Theory]
    [InlineData(1, false, false, false, true, Live2DReaction.Awaken)]
    [InlineData(10, true, true, true, false, Live2DReaction.Hurt)]
    [InlineData(3, false, true, false, false, Live2DReaction.Happy)]
    [InlineData(25, false, false, false, false, Live2DReaction.Happy)]
    [InlineData(5, false, false, false, false, Live2DReaction.Focus)]
    [InlineData(2, true, false, false, false, Live2DReaction.Focus)]
    [InlineData(2, false, false, false, false, Live2DReaction.Idle)]
    public void SelectCombatReaction_PrioritizesEventsWithoutOverfiringBasicHits(
        int combo, bool isCrit, bool synergy, bool tookDamage, bool awakened, Live2DReaction expected)
    {
        var actual = Live2DProfileCatalog.SelectCombatReaction(combo, isCrit, synergy, tookDamage, awakened);
        Assert.Equal(expected, actual);
    }
}
