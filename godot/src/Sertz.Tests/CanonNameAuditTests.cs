using Sertz.Core.Ai;
using Sertz.Core.Combat;
using Sertz.Core.Narrative;
using Sertz.Core.Relics;
using Xunit;

namespace Sertz.Tests;

public sealed class CanonNameAuditTests
{
    [Fact]
    public void AllRemakeLoreRelicsSkillsAndEnemies_ContainZeroForbiddenNames()
    {
        var texts = new List<string>();
        texts.AddRange(CanonLore.AllScriptTexts());
        texts.AddRange(RelicCatalog.All.SelectMany(r => new[] { r.Name, r.RuleSummary, r.TradeoffSummary }));
        texts.AddRange(HaruSwordsmanship.Skills.Values.SelectMany(s => new[] { s.Name, s.RoleTag }));
        texts.AddRange(EnemyAiMachine.Specs.Values.SelectMany(e => new[] { e.DisplayName, e.RoleLabel }));
        texts.AddRange(BossDioAi.Patterns.Values.Select(p => p.Name));

        var forbiddenHits = NameAudit.FindForbiddenMatches(texts);
        Assert.Empty(forbiddenHits);
    }
}
