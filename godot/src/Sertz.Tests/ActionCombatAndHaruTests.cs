using Sertz.Core.Combat;
using Xunit;

namespace Sertz.Tests;

public sealed class ActionCombatAndHaruTests
{
    [Fact]
    public void ThreeHitCombo_InputBuffer150ms_AndDashCancel_WorkCleanly()
    {
        var ctrl = new ActionCombatController();

        ctrl.QueueInput(CombatActionType.Attack);
        var hit1 = ctrl.Tick(16);
        Assert.True(hit1.AttackStarted);
        Assert.Equal(1, hit1.ActiveComboHit!.Step);

        // 1단 선딜(65) + 활성(95) + 후딜 일부(100) 지나고 150ms 입력 버퍼로 2타 선입력
        ctrl.Tick(65);
        ctrl.Tick(95);
        ctrl.Tick(40);
        ctrl.QueueInput(CombatActionType.Attack); // 후딜 120ms 남음 — 150ms 버퍼 안에 소비돼야 함
        var hit2 = ctrl.Tick(60); // 남은 후딜 60ms → <= 70ms 캔슬 윈도우 도달
        Assert.True(hit2.AttackStarted);
        Assert.Equal(2, hit2.ActiveComboHit!.Step);

        // 2타 선딜 중 대시 캔슬
        ctrl.QueueInput(CombatActionType.Dash);
        var dash = ctrl.Tick(16);
        Assert.True(dash.DashStarted);
        Assert.True(dash.DashCancelledRecovery);
        Assert.True(ctrl.IsInvulnerable);
    }

    [Fact]
    public void PerfectDodge_GrantsResourcesAndCounterEmpower_AndAccessibilityScalesFeedback()
    {
        var ctrl = new ActionCombatController();
        ctrl.QueueInput(CombatActionType.Dash);
        ctrl.Tick(16);

        var dodge = ctrl.EvaluateIncomingThreat();
        Assert.True(dodge.Triggered);
        Assert.True(dodge.SwordAuraGain >= 25);
        Assert.True(ctrl.IsCounterEmpowered);

        var mutedAcc = new AccessibilityConfig(ScreenShakeScale: 0.0, FlashIntensityScale: 0.25, HitstopEnabled: false);
        var fb = ctrl.TriggerImpact(60, 0.5, 0.8, 200, mutedAcc);
        Assert.Equal(0, fb.HitstopMs);
        Assert.Equal(0.0, fb.CameraTrauma);
        Assert.Equal(0.2, fb.FlashAlpha, precision: 5);
    }

    [Fact]
    public void HaruSkillLoop_DetonateAddsShockAndTriggersSupernovaBeforeIssen()
    {
        var haru = new HaruSwordsmanship();
        IReadOnlyList<ActiveStatus> target = [];
        var def = new DefenderStats(FlatDefense: 2, DefensePercent: 0.1);

        var s1 = haru.TryCastSkill(HaruSkillId.CrimsonSlash, 45, 0.15, 1.7, target, in def);
        Assert.True(s1.Succeeded);
        target = s1.UpdatedTargetStatuses;
        Assert.Equal(2, StatusEffects.Aggregate(target)[StatusKey.Bleed]);

        var s2 = haru.TryCastSkill(HaruSkillId.StarlightBrand, 45, 0.15, 1.7, target, in def);
        Assert.True(s2.Succeeded);
        target = s2.UpdatedTargetStatuses;
        Assert.Equal(2, StatusEffects.Aggregate(target)[StatusKey.Mark]);

        haru.AddResources(30, 0);
        var s3 = haru.TryCastSkill(HaruSkillId.ResonanceDetonate, 45, 0.15, 1.7, target, in def);
        Assert.True(s3.Succeeded);
        Assert.NotNull(s3.Synergy);
        // 공명 기폭이 감전을 더하므로 출혈과 낙인만 있을 때의 혈액 폭발보다 3중 반응이 우선한다.
        Assert.Equal(SynergyReactionType.OathSupernova, s3.Synergy!.Type);
        var remaining = StatusEffects.Aggregate(s3.UpdatedTargetStatuses);
        Assert.Equal(1, remaining[StatusKey.Stun]);
        Assert.DoesNotContain(StatusKey.Mark, remaining.Keys);
        Assert.DoesNotContain(StatusKey.Shock, remaining.Keys);
        Assert.DoesNotContain(StatusKey.Bleed, remaining.Keys);

        // 일섬: 출혈/낙인 대상 확정 치명타
        haru.AddResources(50, 0);
        var freshMarked = StatusEffects.ApplyStatus([], StatusKey.Mark, 1);
        var s4 = haru.TryCastSkill(HaruSkillId.Issen, 45, 0.0, 2.0, freshMarked, in def, critRoll01: 0.99);
        Assert.True(s4.Succeeded);
        Assert.True(s4.Damage!.Value.IsCritical);
    }
}
