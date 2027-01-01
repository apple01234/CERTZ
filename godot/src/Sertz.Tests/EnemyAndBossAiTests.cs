using Sertz.Core.Ai;
using Xunit;

namespace Sertz.Tests;

public sealed class EnemyAndBossAiTests
{
    [Fact]
    public void ThreeEnemyArchetypes_HaveDistinctRolesAndTelegraphs()
    {
        var thought = new EnemyAiMachine(EnemyArchetype.Thought);
        var dokkaebi = new EnemyAiMachine(EnemyArchetype.Dokkaebi);
        var warden = new EnemyAiMachine(EnemyArchetype.CursedWarden);

        // 사념체: 사거리 내 진입 시 직선 돌진 전조 → 실행
        var t1 = thought.Tick(16, 160, 0);
        Assert.True(t1.StartedTelegraph);
        Assert.Equal(TelegraphShape.DashLine, t1.ActiveTelegraph);
        var t2 = thought.Tick(600, 160, 0);
        Assert.True(t2.ExecutedAttack);
        Assert.Equal(0, t2.MoveX);
        Assert.True(thought.Tick(16, 160, 0).MoveX > 0);

        // 도깨비: 너무 가까우면 후퇴(Retreat)
        var dRetreat = dokkaebi.Tick(16, 50, 0);
        Assert.Equal(EnemyState.Retreat, dRetreat.State);
        Assert.True(dRetreat.MoveX < 0);

        // 저주받은 파수꾼: 접근 중 전방 방어 + 근접 시 원형 영역 전조
        var wGuard = warden.Tick(16, 260, 0);
        Assert.True(wGuard.IsGuardingFront);
        var wRing = warden.Tick(16, 100, 0);
        Assert.Equal(TelegraphShape.AreaRing, wRing.ActiveTelegraph);
    }

    [Fact]
    public void BossDio_TransitionsToPhase2At55Percent_AndOpensCounterWindowOnPerfectDodge()
    {
        var dio = new BossDioAi();
        Assert.Equal(DioPhase.Phase1NobleBlade, dio.Phase);

        // 1페이즈 전조 및 실행 (초기 쿨다운 600ms 해소 시 즉시 전조 개시)
        var tele = dio.Tick(700, 1800, 1800, 120, 0);
        Assert.True(tele.StartedTelegraph);
        var exec = dio.Tick(600, 1800, 1800, 120, 0);
        Assert.True(exec.ExecutedAttack);

        // 저스트 회피 시 즉시 반격 윈도우 개방
        dio.OnPlayerPerfectDodged(500);
        var counter = dio.Tick(16, 1800, 1800, 120, 0);
        Assert.True(counter.IsCounterWindowOpen);
        Assert.Equal(1450, dio.CounterDurationMs);
        Assert.Equal(dio.CounterDurationMs - 16, dio.StateTimerMs);

        // HP 55% 이하 → Phase 2 다크니스 크리스탈 전환
        var p2 = dio.Tick(16, 950, 1800, 120, 0);
        Assert.True(p2.EnteredPhase2ThisTick);
        Assert.Equal(DioPhase.Phase2DarknessCrystal, p2.Phase);
    }

    [Fact]
    public void Dio_ThoughtWaveWaitsForArrivalAndKeepsItsFullCounterWindow()
    {
        var dio = new BossDioAi();
        for (int frame = 0; frame < 600; frame++)
        {
            var tick = dio.Tick(17, 1800, 1800, 90, 0);
            if (tick.ExecutedAttack && tick.ActivePattern?.Id == DioPatternId.ThoughtWave) break;
        }
        Assert.Equal(DioPatternId.ThoughtWave, dio.ActivePattern!.Id);
        Assert.Equal(DioActionState.Executing, dio.State);
        var waiting = dio.Tick(700, 1800, 1800, 320, 0, volleyInFlight: true);
        Assert.False(waiting.ExecutedAttack);
        Assert.False(waiting.IsCounterWindowOpen);
        Assert.True(dio.Tick(17, 1800, 1800, 320, 0).IsCounterWindowOpen);
        Assert.Equal(dio.ActivePattern.CounterWindowMs, dio.StateTimerMs);
    }

    [Fact]
    public void TelegraphEdges_RespectFacingAndSafeCenter()
    {
        Assert.True(AttackZone.Contains(TelegraphShape.DashLine, 210, -42, 42, 210));
        Assert.False(AttackZone.Contains(TelegraphShape.DashLine, 211, 0, 42, 210));
        Assert.False(AttackZone.Contains(TelegraphShape.DashLine, -1, 0, 42, 210));
        Assert.False(AttackZone.Contains(TelegraphShape.DashLine, 80, 43, 42, 210));
        Assert.False(AttackZone.Contains(TelegraphShape.Annulus, 77, 0, 210));
        Assert.True(AttackZone.Contains(TelegraphShape.Annulus, 78, 0, 210));
        Assert.True(AttackZone.Contains(TelegraphShape.AreaRing, 0, 165, 165));
        Assert.False(AttackZone.Contains(TelegraphShape.AreaRing, 0, 166, 165));
    }

    [Fact]
    public void Dio_WalkingIntoRangeDoesNotSkipAnAttack()
    {
        var boss = new BossDioAi();
        boss.Tick(700, 1800, 1800, 550, 0);
        Assert.Equal(DioPatternId.NobleSlash, boss.Tick(16, 1800, 1800, 80, 0).ActivePattern!.Id);
    }
}
