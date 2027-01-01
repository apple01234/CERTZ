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
    public void LastFrameSkillBufferFiresOnceAndCanStillBeCancelledByDash()
    {
        var ctrl = new ActionCombatController();
        ctrl.QueueInput(CombatActionType.Skill2, 150);
        Assert.Equal(CombatActionType.None, ctrl.BufferedAction);
        ctrl.QueueInput(CombatActionType.Skill2, 149);
        for (int i = 0; i < 8; i++)
        {
            ctrl.QueueInput(CombatActionType.Attack);
            Assert.Equal(CombatActionType.None, ctrl.Tick(17).TriggeredSkill);
        }
        Assert.Equal(CombatActionType.Skill2, ctrl.Tick(17).TriggeredSkill);
        Assert.Equal(CombatActionType.None, ctrl.Tick(17).TriggeredSkill);
        ctrl.QueueInput(CombatActionType.Skill3, 100);
        ctrl.QueueInput(CombatActionType.Dash);
        Assert.True(ctrl.Tick(17).DashStarted);
        Assert.Equal(CombatActionType.None, ctrl.BufferedAction);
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

    [Fact]
    public void Issen_CannotUseItsOwnBleedForGuaranteedCritical()
    {
        var sword = new HaruSwordsmanship();
        sword.AddResources(40, 0);
        var hit = sword.TryCastSkill(HaruSkillId.Issen, 45, 0, 2, [], default, critRoll01: 0.99);
        Assert.False(hit.Damage!.Value.IsCritical);
        Assert.Contains(hit.UpdatedTargetStatuses, s => s.Key == StatusKey.Bleed);
    }

    [Theory]
    [InlineData(139, 0, true)]
    [InlineData(140, 0, false)]
    [InlineData(199, 60, true)]
    [InlineData(200, 60, false)]
    [InlineData(219, 80, true)]
    [InlineData(220, 80, false)]
    public void DodgeWindow_UsesElapsedTimeAndPaysOnce(int elapsed, int extension, bool expected)
    {
        var ctrl = new ActionCombatController();
        Assert.False(ctrl.EvaluateIncomingThreat(extension).Triggered);
        ctrl.QueueInput(CombatActionType.Dash);
        ctrl.Tick(16);
        ctrl.Tick(elapsed);
        Assert.Equal(expected, ctrl.EvaluateIncomingThreat(extension).Triggered);
        Assert.False(ctrl.EvaluateIncomingThreat(extension).Triggered);
    }

    [Fact]
    public void BufferedDash_WinsAgainstAttackOrSkillDuringHitstop()
    {
        var ctrl = new ActionCombatController();
        ctrl.TriggerImpact(60, 0, 0, 0, new());
        ctrl.QueueInput(CombatActionType.Dash);
        ctrl.QueueInput(CombatActionType.Skill1);
        ctrl.QueueInput(CombatActionType.Attack);
        ctrl.Tick(60);
        Assert.True(ctrl.Tick(16).DashStarted);
    }

    [Fact]
    public void GroupCast_PerTargetStatusAndDefense_OneCostOnePayout()
    {
        var sword = new HaruSwordsmanship();
        var fresh = new SkillTarget([], default, CritRoll: 1);
        var armored = new SkillTarget([], new(10, 0.3), CritRoll: 1);
        var hits = sword.TryCastGroup(HaruSkillId.CrimsonSlash, 50, 0, 2, [fresh, armored]);
        Assert.All(hits, h => Assert.Equal(2, StatusEffects.Aggregate(h.UpdatedTargetStatuses)[StatusKey.Bleed]));
        Assert.True(hits[0].Damage!.Value.FinalDamage > hits[1].Damage!.Value.FinalDamage);
        Assert.Equal(18, sword.SwordAura);
        Assert.Equal(10, sword.Resonance);
        Assert.False(sword.TryCastGroup(HaruSkillId.CrimsonSlash, 50, 0, 2, [fresh])[0].Succeeded);
        Assert.Equal(18, sword.SwordAura);
        var bleeding = armored with { Statuses = hits[1].UpdatedTargetStatuses };
        var marked = sword.TryCastGroup(HaruSkillId.StarlightBrand, 50, 0, 2, [fresh, bleeding], cooldownMultiplier: 0.9);
        Assert.Equal(3, sword.SwordAura);
        Assert.Equal(40, sword.Resonance);
        Assert.Equal(2880, sword.GetCooldownMs(HaruSkillId.StarlightBrand));
        Assert.False(sword.TryCastGroup(HaruSkillId.ResonanceDetonate, 50, 0, 2, [fresh])[0].Succeeded);
        Assert.Equal(0, sword.GetCooldownMs(HaruSkillId.ResonanceDetonate));
        sword.AddResources(22, 0);
        var prepared = marked.Select(m => fresh with { Statuses = m.UpdatedTargetStatuses }).ToArray();
        var detonated = sword.TryCastGroup(HaruSkillId.ResonanceDetonate, 50, 0, 2, prepared);
        Assert.Equal(SynergyReactionType.ChainDetonator, detonated[0].Synergy!.Type);
        Assert.Equal(SynergyReactionType.OathSupernova, detonated[1].Synergy!.Type);
        Assert.Equal(52 + detonated[1].Synergy!.ResonanceGain, sword.Resonance);
        Assert.Equal(0, sword.SwordAura);
        var reversed = new HaruSwordsmanship();
        reversed.AddResources(25, 40);
        var other = reversed.TryCastGroup(HaruSkillId.ResonanceDetonate, 50, 0, 2, prepared.Reverse().ToArray());
        Assert.Equal(sword.Resonance, reversed.Resonance);
        Assert.Equal(detonated[0].Damage, other[1].Damage);
        Assert.Equal(detonated[1].Damage, other[0].Damage);
    }

    [Fact]
    public void Resonance_WaitsForPlayerAndCannotRenewDuringRage()
    {
        var sword = new HaruSwordsmanship();
        sword.AddResources(0, 95);
        sword.TryCastSkill(HaruSkillId.CrimsonSlash, 10, 0, 2, [], default);
        Assert.Equal(100, sword.Resonance);
        Assert.False(sword.IsBerserkerActive);
        Assert.True(sword.TryAwakenBerserker());
        Assert.Equal(30, sword.AuraCost(HaruSkillId.Issen));
        sword.AddResources(0, 100);
        Assert.False(sword.TryAwakenBerserker());
        sword.Tick(9000);
        Assert.Equal(40, sword.AuraCost(HaruSkillId.Issen));
    }

    [Theory]
    [InlineData(true, 0, 40)]
    [InlineData(false, 7000, 25)]
    public void SwordUnlock_DodgeCanReopenIssen(bool swordDrawn, int cooldown, int aura)
    {
        var sword = new HaruSwordsmanship();
        sword.AddResources(40, 0);
        sword.TryCastSkill(HaruSkillId.Issen, 45, 0, 2, [], default);
        var combat = new ActionCombatController();
        combat.QueueInput(CombatActionType.Dash);
        combat.Tick(16);
        sword.RewardDodge(combat.EvaluateIncomingThreat(), swordDrawn);
        sword.RewardDodge(combat.EvaluateIncomingThreat(), swordDrawn);
        Assert.Equal(cooldown, sword.GetCooldownMs(HaruSkillId.Issen));
        Assert.Equal(aura, sword.SwordAura);
    }

    [Fact]
    public void FamilyTraits_ChangeRoutesIntoDetonation()
    {
        Assert.True(FamilyStyle.For("warrior").FinisherMark);
        Assert.True(FamilyStyle.For("thief").DashShock);
        Assert.Equal(24, FamilyStyle.For("pirate").FinisherAura);
        Assert.Equal(215, FamilyStyle.For("ranger").Reach(HaruSkillId.StarlightBrand));
        var sword = new HaruSwordsmanship { Style = FamilyStyle.For("mage") };
        sword.AddResources(25, 0);
        var slash = sword.TryCastSkill(HaruSkillId.CrimsonSlash, 45, 0, 2, [], default);
        var burst = sword.TryCastSkill(HaruSkillId.ResonanceDetonate, 45, 0, 2, slash.UpdatedTargetStatuses, default);
        Assert.Equal(SynergyReactionType.Overload, burst.Synergy!.Type);
    }

    [Fact]
    public void WarriorMustDetonateDuringTheSameEnemysOpening()
    {
        var primed = StatusEffects.ApplyStatus(StatusEffects.ApplyStatus([], StatusKey.Bleed), StatusKey.Mark);
        var exposed = new SkillTarget([], default, CounterWindow: true);
        var sword = new HaruSwordsmanship();
        sword.AddResources(25, 0);
        sword.TryCastGroup(HaruSkillId.ResonanceDetonate, 40, 0, 2, [new(primed, default), exposed]);
        Assert.Equal(0, sword.SwordAura);
        sword.Tick(4500);
        sword.AddResources(25, 0);
        var ready = exposed with { Statuses = primed };
        sword.TryCastGroup(HaruSkillId.ResonanceDetonate, 40, 0, 2, [ready, ready]);
        Assert.Equal(22, sword.SwordAura);
    }

    [Theory]
    [InlineData("ranger", StatusKey.Mark, 8, 28)]
    [InlineData("thief", StatusKey.Shock, 18, 40)]
    public void SetupOnlyRewardsOnceAndCannotBeReplayedBySwitchingFamily(string family, StatusKey key, int plain, int reward)
    {
        var sword = new HaruSwordsmanship { Style = FamilyStyle.For(family) };
        var fresh = new SkillTarget([], default);
        var primed = fresh with { Statuses = StatusEffects.ApplyStatus([], key) };
        sword.TryCastGroup(HaruSkillId.CrimsonSlash, 40, 0, 2, [fresh]);
        Assert.Equal(plain, sword.SwordAura);
        sword.Tick(2200);
        var hits = sword.TryCastGroup(HaruSkillId.CrimsonSlash, 40, 0, 2, [fresh, primed, primed]);
        Assert.Equal(plain + reward, sword.SwordAura);
        Assert.DoesNotContain(hits[0].UpdatedTargetStatuses, s => s.Key == StatusKey.Mark);
        Assert.Contains(hits[1].UpdatedTargetStatuses, s => s.Key == StatusKey.Mark);
        sword.Style = FamilyStyle.For("mage");
        Assert.False(sword.TryCastGroup(HaruSkillId.CrimsonSlash, 40, 0, 2, [primed])[0].Succeeded);
        Assert.Equal(plain + reward, sword.SwordAura);
        Assert.Null(sword.LinkNotice);
    }

    [Fact]
    public void MageChoosesBetweenRepeatingFrostAndDetonatingTheBrand()
    {
        foreach (bool mark in new[] { false, true })
        {
            var sword = new HaruSwordsmanship { Style = FamilyStyle.For("mage") };
            sword.AddResources(mark ? 15 : 0, 0);
            var target = sword.TryCastSkill(HaruSkillId.CrimsonSlash, 45, 0, 2, [], default).UpdatedTargetStatuses;
            if (mark) target = sword.TryCastSkill(HaruSkillId.StarlightBrand, 45, 0, 2, target, default).UpdatedTargetStatuses;
            var hit = sword.TryCastSkill(HaruSkillId.ResonanceDetonate, 45, 0, 2, target, default);
            Assert.Equal(mark ? SynergyReactionType.OathSupernova : SynergyReactionType.Overload, hit.Synergy?.Type);
            Assert.Equal(0, sword.SwordAura);
            Assert.Equal(!mark, sword.TryCastSkill(HaruSkillId.CrimsonSlash, 45, 0, 2, hit.UpdatedTargetStatuses, default).Succeeded);
        }
    }

    [Fact]
    public void PirateNeedsBloodBurstNotJustAnyFinisherHit()
    {
        var sword = new HaruSwordsmanship { Style = FamilyStyle.For("pirate") };
        sword.AddResources(40, 0);
        sword.TryCastSkill(HaruSkillId.Issen, 40, 0, 2, [], default);
        Assert.Equal(0, sword.SwordAura);
        sword.Tick(7000);
        sword.AddResources(40, 0);
        var mark = new SkillTarget(StatusEffects.ApplyStatus([], StatusKey.Mark), default);
        var hits = sword.TryCastGroup(HaruSkillId.Issen, 40, 0, 2, [mark, mark]);
        Assert.All(hits, hit => Assert.Equal(SynergyReactionType.BloodBurst, hit.Synergy?.Type));
        Assert.Equal(25, sword.SwordAura);
    }

    [Fact]
    public void ArmorAndConditionalRelics_RespectTheirTriggers()
    {
        Assert.Equal(80, DamageModel.IncomingDamage(100, 25, 1));
        Assert.Equal(96, DamageModel.IncomingDamage(100, 25, 1.2));
        var build = Sertz.Core.Relics.RelicCatalog.BuildProfile([
            Sertz.Core.Relics.RelicCatalog.FindById("resonant_executioner_brand")!,
            Sertz.Core.Relics.RelicCatalog.FindById("resonant_mirror_step")!
        ]);
        var mark = StatusEffects.ApplyStatus([], StatusKey.Mark);
        Assert.Equal(1.20, build.DamageAgainst([], false), 5);
        Assert.Equal(1.20 * 1.35, build.DamageAgainst([], true), 5);
        Assert.Equal(1.20 * 1.30, build.DamageAgainst(mark, false), 5);
        Assert.Equal(1.20 * 1.30 * 1.35, build.DamageAgainst(mark, true), 5);
    }

    [Fact]
    public void CombatClock_OneHourAt60Hz_StaysResponsiveAndBounded()
    {
        var ctrl = new ActionCombatController();
        var sword = new HaruSwordsmanship();
        int attacks = 0, dodges = 0, awakenings = 0;
        for (int frame = 1; frame <= 216_000; frame++)
        {
            int ms = frame % 3 == 1 ? 16 : 17;
            ctrl.QueueInput(frame % 90 == 0 ? CombatActionType.Dash : CombatActionType.Attack);
            var step = ctrl.Tick(ms, 1 + sword.CurrentAttackSpeedBonus);
            sword.Tick(ms);
            if (step.AttackStarted) { attacks++; sword.AddResources(10, 5); }
            if (step.DashStarted)
            {
                dodges++;
                sword.RewardDodge(ctrl.EvaluateIncomingThreat(), true);
            }
            if (frame % 57 == 0)
                sword.TryCastSkill((HaruSkillId)((frame / 57) % 4), 50, 0, 2, [], default);
            if (sword.TryAwakenBerserker()) awakenings++;
            if (frame % 18000 != 0) continue;
            Assert.InRange(sword.SwordAura, 0, 100);
            Assert.InRange(sword.Resonance, 0, 100);
            Assert.True(attacks > 200 && dodges > 50 && awakenings > 5);
            attacks = dodges = awakenings = 0;
        }
    }
}
