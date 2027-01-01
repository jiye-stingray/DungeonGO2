using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DungeonGO2.Battle;
using DungeonGO2.BattleLab;
using DungeonGO2.Run;
using NUnit.Framework;

namespace DungeonGO2.BattleLabTests
{
    /// <summary>BattleLab 의 런 방식(--run).</summary>
    public class RunLabTests
    {
        private static readonly string Assets = FindAssets();
        private static string RunFile => Path.Combine(Assets, "Data", "Run", "trial-run.json");

        private static string FindAssets()
        {
            for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
            {
                var assets = Path.Combine(dir.FullName, "Assets");
                if (File.Exists(Path.Combine(assets, "Data", "Run", "trial-run.json"))) return assets;
            }

            throw new DirectoryNotFoundException("Assets/Data/Run is not above the test folder");
        }

        private static (int Code, string Out, string Err) Cli(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var code = LabCli.Run(args, output, error);
            return (code, output.ToString(), error.ToString());
        }

        private static RunData Data() => RunData.Read(RunExperiment.ReadFiles(new RunOptions { Run = RunFile }));

        /// <summary>지금 자동전투(auto)로 런 하나를 돌린다.</summary>
        private static RunResult Auto(CardPicker picker, int seed, int stepLimit) => RunRunner.Play(Data(), picker, (_, __) => new AutoStyle(), seed, stepLimit);

        [Test]
        public void Output_IsTheSameForAnyThreadCount()
        {
            foreach (var format in RunCli.Formats.Keys)
            {
                var one = Cli("--run", RunFile, "--games", "60", "--format", format, "--threads", "1");
                var many = Cli("--run", RunFile, "--games", "60", "--format", format, "--threads", "8");
                Assert.That(one.Code, Is.EqualTo(0), one.Err);
                Assert.That(many.Out, Is.EqualTo(one.Out), format);
            }
        }

        [Test]
        public void Table_HasEveryPickerAndEveryCard()
        {
            var run = Cli("--run", RunFile, "--games", "30");
            var lines = run.Out.Split('\n');

            Assert.That(run.Code, Is.EqualTo(0), run.Err);
            foreach (var picker in CardPickers.Names) Assert.That(lines.Count(line => line == "cards, picker=" + picker + " play=auto"), Is.EqualTo(1));
            foreach (var card in Data().Catalog.Augments) Assert.That(lines.Count(line => line.StartsWith(card.Id + " ")), Is.EqualTo(CardPickers.Names.Count), card.Id);
            Assert.That(lines.Count(line => line.StartsWith("random/auto  grade/auto ") || line.StartsWith("random/auto  tag/auto ")), Is.EqualTo(2));
            Assert.That(run.Err, Does.StartWith("speed: 90 runs"));
        }

        /// <summary>JSON 의 판별 패배 수를 더하면 진 런 수다. 한 런은 한 판에서만 진다.</summary>
        [Test]
        public void Json_LostAtAddsUpToTheLosses()
        {
            var run = Cli("--run", RunFile, "--games", "80", "--format", "json", "--picker", "random");
            var picker = JsonNode.Parse(run.Out)!["pickers"]![0]!;
            var lost = picker["lostAt"]!.AsArray().Sum(node => (int)node!);

            Assert.That(lost, Is.EqualTo((int)picker["finished"]! - (int)picker["wins"]!));
            Assert.That(picker["lostAt"]!.AsArray().Count, Is.EqualTo(5));
        }

        /// <summary>한 런을 터미널로 따라간다. 판마다 한 줄, 이긴 판 뒤(마지막 빼고) 3택 한 줄이다.</summary>
        [Test]
        public void Trace_FollowsOneRun()
        {
            var run = Cli("--run", RunFile, "--games", "1", "--seed", "7", "--picker", "grade", "--format", "trace");
            var lines = run.Out.TrimEnd('\n').Split('\n');
            var battles = lines.Count(line => line.StartsWith("  battle "));
            var wins = lines.Count(line => line.StartsWith("  battle ") && line.Contains(" Win "));
            var offers = lines.Count(line => line.StartsWith("  offer "));

            Assert.That(lines[0], Is.EqualTo("run picker=grade play=auto seed=7"));
            Assert.That(lines[1], Does.StartWith("  battle 1 seed=" + RunSeeds.Battle(7, 0) + " "));
            Assert.That(offers, Is.EqualTo(Math.Min(wins, 4)));
            Assert.That(lines.Last(), Is.EqualTo(battles == 5 && wins == 5 ? "  end Win" : "  end Lose"));
        }

        [Test]
        public void SameSeed_SameRun_AndTheBattleSeedsComeFromTheRunSeed()
        {
            var a = Auto(new TagPicker(), 31, 100000);
            var b = Auto(new TagPicker(), 31, 100000);

            Assert.That(Describe(a), Is.EqualTo(Describe(b)));
            Assert.That(a.Battles.Select(battle => battle.Seed), Is.EqualTo(a.Battles.Select(battle => RunSeeds.Battle(31, battle.BattleIndex))));
            Assert.That(a.Battles[0].StartHp, Is.EqualTo(1000));
        }

        /// <summary>나(runfirst)는 같은 코스트의 순서만 바꾼다. 런 카드가 없는 첫 판은 지금 방식(auto)과 같게 싸운다.</summary>
        [Test]
        public void RunFirst_WithoutRunSkills_FightsLikeAuto()
        {
            RunPlays.TryGet("runfirst", out var runFirst);
            for (var seed = 1; seed <= 40; seed++)
            {
                var auto = Auto(new RandomPicker(), seed, 100000).Battles[0];
                var other = RunRunner.Play(Data(), new RandomPicker(), runFirst, seed, 100000).Battles[0];
                Assert.That((other.Outcome, other.Rounds, other.HpLeft), Is.EqualTo((auto.Outcome, auto.Rounds, auto.HpLeft)), "seed " + seed);
            }
        }

        /// <summary>
        /// 나(runfirst)는 자동전투를 다시 구현한 것이라, 같은 코스트의 런 스킬과 겨루지 않는 턴은 자동전투(AutoBattlePolicy.Choose)와 같은 것을 골라야 한다.
        /// 회복(코스트 1, HP 가 낮을 때만 후보)과 전체 베기(코스트 3)를 가진 런으로 시험 런 다섯 판을 플레이어 턴마다 맞대어 본다.
        /// 회복 먼저, 모으기, 전체 공격이 모두 나온다.
        /// </summary>
        [Test]
        public void RunFirst_ChoosesLikeTheAutoBattlePolicy_WithoutACostTie()
        {
            var data = Data();
            var owned = new[] { new OwnedAugment("aug_heal", 1, 0, 2), new OwnedAugment("aug_cleave", 1, 1, 3) };
            var turns = 0;
            var kinds = new HashSet<string>();
            // 카드 둘을 얻으려면 3택 둘을 지나야 하므로 세 번째 판부터 본다.
            for (var battleIndex = 2; battleIndex < data.BattleCount; battleIndex++)
            {
                for (var seed = 1; seed <= 50; seed++)
                {
                    var state = new RunState(seed, RunPhase.Battle, battleIndex, 1000, 1000, 2, owned, null, null, Picks(battleIndex, "aug_heal", "aug_cleave"));
                    var setup = RunSession.Restore(data, state).PrepareBattle();
                    var battle = BattleFiles.Start(setup);
                    var style = new Compare(setup.AutoBattlePolicy, battle.State);
                    var game = GameRunner.Play(_ => battle, style, seed, 100000);
                    Assert.That(game.Error, Is.Null);
                    turns += style.Turns;
                    kinds.UnionWith(style.Kinds);
                }
            }

            Assert.That(turns, Is.GreaterThan(1000));
            Assert.That(kinds, Is.SupersetOf(new[] { "basic", "heal", "aoe" }));
        }

        /// <summary>코스트로 줄 세우지 않는 정책(목록 순서)에서는 나도 목록 순서 그대로다. 런 스킬을 앞세우지 않는다.</summary>
        [Test]
        public void RunFirst_KeepsTheListOrder_WhenThePolicyDoesNotSortByCost()
        {
            var state = new RunState(1, RunPhase.Battle, 2, 1000, 1000, 2,
                new[] { new OwnedAugment("aug_heal", 1, 0, 2), new OwnedAugment("aug_cleave", 1, 1, 3) }, null, null, Picks(2, "aug_heal", "aug_cleave"));
            var setup = RunSession.Restore(Data(), state).PrepareBattle();
            var player = BattleFiles.Start(setup).State.Units[0];
            var sequential = new AutoBattlePolicy(SkillPriority.Sequential, 50, 3, EnergyUse.Immediate, true);

            Assert.That(RunPlays.Order(sequential, player.Skills), Is.EqualTo(player.Skills));
            Assert.That(RunPlays.Order(setup.AutoBattlePolicy, player.Skills).First().Def.Id, Is.EqualTo("skill_cleave"));
        }

        /// <summary>
        /// 런 패시브의 사용은 발동한 수에, 플레이어 피해에 그 패시브의 조건부 피해가 붙은 수를 더한 것이다.
        /// 진화한 맹독 사냥꾼은 일반 공격마다 독을 걸고(발동), 독 5스택인 적에게 스킬 피해가 더해진다(조건부 피해).
        /// </summary>
        [Test]
        public void CountUses_CountsTriggersAndConditionalBonuses()
        {
            var data = Data();
            var owned = new[] { new OwnedAugment("aug_venom_hunter", 3, 0, null) };
            var picks = new[] { new RunPick(0, "aug_venom_hunter", 1, null), new RunPick(1, "aug_venom_hunter", 2, null), new RunPick(2, "aug_venom_hunter", 3, null) };
            var counted = 0;
            var triggers = 0;
            var bonuses = 0;
            for (var seed = 1; seed <= 20; seed++)
            {
                var run = RunSession.Restore(data, new RunState(seed, RunPhase.Battle, 3, 1000, 1000, 1, owned, null, null, picks));
                var setup = run.PrepareBattle();
                // 독이 한 대상에 쌓이도록 적을 잘 죽지 않는 하나로 줄인다.
                setup.Enemies = setup.Enemies.Take(1).ToList();
                setup.Enemies[0].Modifiers.Add(new StatModifier(StatType.Hp, ModifierKind.Flat, 5000, new StatSource(StatSourceKind.Equipment, 0)));
                var battle = BattleFiles.Start(setup);
                var game = GameRunner.Play(_ => battle, new AutoStyle(), seed, 100000);
                Assert.That(game.Finished, Is.True, game.Error);
                var uses = new Dictionary<string, int>();
                RunRunner.CountUses(run, battle, uses);

                var me = battle.State.Units[0];
                var hunter = me.Skills.Single(skill => skill.Def.Id == "passive_venom_hunter_evolved").InstanceId;
                counted += uses.TryGetValue("aug_venom_hunter", out var count) ? count : 0;
                triggers += battle.State.Events.Count(e => e.Type == EventType.PassiveTriggered && ((PassiveTriggeredPayload)e.Payload).SkillInstanceId == hunter);
                bonuses += battle.State.Events.Where(e => e.Type == EventType.Damaged && e.ActorId == me.UnitId)
                    .Sum(e => ((DamageResult)e.Payload).ConditionalBonuses.Count(bonus => bonus.SkillInstanceId == hunter));
            }

            Assert.That(triggers, Is.GreaterThan(0));
            Assert.That(bonuses, Is.GreaterThan(0));
            Assert.That(counted, Is.EqualTo(triggers + bonuses));
        }

        /// <summary>앞의 3택에서 카드를 차례로 한 장씩 얻고 나머지는 건너뛴 기록.</summary>
        private static RunPick[] Picks(int battles, params string[] ids) =>
            Enumerable.Range(0, battles).Select(i => new RunPick(i, i < ids.Length ? ids[i] : null, i < ids.Length ? 1 : 0, null)).ToArray();

        /// <summary>턴마다 나와 자동전투의 고름을 맞대고, 같으면 그것을 낸다.</summary>
        private sealed class Compare : PlayStyle
        {
            private readonly AutoBattlePolicy _policy;
            private readonly BattleState _state;
            private readonly RunFirstStyle _runFirst;

            public Compare(AutoBattlePolicy policy, BattleState state)
            {
                _policy = policy;
                _state = state;
                _runFirst = new RunFirstStyle(policy, state);
            }

            public int Turns { get; private set; }
            public HashSet<string> Kinds { get; } = new HashSet<string>();

            public override Decision Decide(BattleUnit player)
            {
                var auto = _policy.Choose(player, RunPlays.LivingEnemies(_state, player));
                var mine = _runFirst.Decide(player);
                Assert.That(mine.Skill, Is.SameAs(auto), "turn " + Turns);
                Turns++;
                Kinds.Add(auto == null ? "basic" : auto.Def.Heals ? "heal" : auto.Def.TargetType == TargetType.AllEnemies ? "aoe" : "single");
                return mine;
            }
        }

        /// <summary>지금 방식은 코스트 1 인 독침을 쓰지 않고, 다(rotate)는 돌아가며 쓰므로 쓴다.</summary>
        [Test]
        public void Rotate_UsesTheCheapRunSkill()
        {
            RunPlays.TryGet("rotate", out var rotate);
            var auto = Enumerable.Range(1, 80).Select(seed => Auto(new TagPicker(), seed, 100000)).ToList();
            var rotated = Enumerable.Range(1, 80).Select(seed => RunRunner.Play(Data(), new TagPicker(), rotate, seed, 100000)).ToList();
            int Venom(IEnumerable<RunResult> runs) => runs.Sum(run => run.Uses.TryGetValue("aug_venom", out var uses) ? uses : 0);

            Assert.That(rotated.Count(run => run.Offers.Any(offer => offer.PickedId == "aug_venom")), Is.GreaterThan(0));
            Assert.That(Venom(auto), Is.EqualTo(0));
            Assert.That(Venom(rotated), Is.GreaterThan(0));
        }

        [Test]
        public void Plays_AreComparedOnTheSameSeeds()
        {
            var one = Cli("--run", RunFile, "--games", "30", "--picker", "random", "--play", "auto,runfirst,rotate", "--format", "json", "--threads", "1");
            var many = Cli("--run", RunFile, "--games", "30", "--picker", "random", "--play", "auto,runfirst,rotate", "--format", "json", "--threads", "8");
            var json = JsonNode.Parse(one.Out)!;

            Assert.That(many.Out, Is.EqualTo(one.Out));
            Assert.That(json["pickers"]!.AsArray().Select(node => (string)node!["play"]!), Is.EqualTo(new[] { "auto", "runfirst", "rotate" }));
            Assert.That(json["comparisons"]!.AsArray().Select(node => (string)node!["b"]!), Is.EqualTo(new[] { "random/runfirst", "random/rotate" }));
        }

        [Test]
        public void Grade_PicksTheHighestGrade()
        {
            var data = Data();
            for (var seed = 1; seed <= 200; seed++)
            {
                var run = new RunSession(data, seed);
                run.FinishBattle(Result.Win, 1000);
                var at = new GradePicker().Pick(run, RunSeeds.Player(seed, 1));
                Assert.That(data.Catalog[run.Offer.AugmentIds[at]].Grade, Is.EqualTo(run.Offer.AugmentIds.Max(id => data.Catalog[id].Grade)));
            }
        }

        /// <summary>가진 카드와 태그가 겹치는 카드를 고른다. 독침을 가진 런은 독 카드가 나오면 그것을 고른다.</summary>
        [Test]
        public void Tag_PrefersCardsSharingATag()
        {
            var data = Data();
            var checkedOne = false;
            for (var seed = 1; seed <= 300 && !checkedOne; seed++)
            {
                var run = new RunSession(data, seed);
                run.FinishBattle(Result.Win, 1000);
                var venom = run.Offer.AugmentIds.ToList().IndexOf("aug_venom");
                if (venom < 0) continue;
                run.Submit(RunChoice.Pick(venom));
                run.FinishBattle(Result.Win, 1000);
                var poison = run.Offer.AugmentIds.Where(id => data.Catalog[id].Tags.Contains(AugmentTag.Poison)).ToList();
                if (poison.Count != 1) continue;

                Assert.That(run.Offer.AugmentIds[new TagPicker().Pick(run, RunSeeds.Player(seed, 1))], Is.EqualTo(poison[0]));
                checkedOne = true;
            }

            Assert.That(checkedOne, Is.True);
        }

        [Test]
        public void Random_SpreadsOverThePositions()
        {
            var data = Data();
            var counts = new int[3];
            for (var seed = 1; seed <= 3000; seed++)
            {
                var run = new RunSession(data, seed);
                run.FinishBattle(Result.Win, 1000);
                counts[new RandomPicker().Pick(run, RunSeeds.Player(seed, 1))]++;
            }

            foreach (var count in counts) Assert.That(count / 3000.0, Is.EqualTo(1.0 / 3).Within(0.04));
        }

        /// <summary>교체는 레벨이 가장 낮은 런 칸, 같으면 등급이 낮은 것을 버린다.</summary>
        [Test]
        public void Replace_DropsTheLowestLevel()
        {
            var data = Data();
            var state = new RunState(1, RunPhase.Battle, 3, 1000, 1000, 2,
                new[] { new OwnedAugment("aug_heal", 2, 0, 2), new OwnedAugment("aug_cleave", 1, 1, 3) }, null, null,
                new[] { new RunPick(0, "aug_heal", 1, null), new RunPick(1, "aug_cleave", 1, null), new RunPick(2, "aug_heal", 2, null) });
            Assert.That(CardPicker.Replace(RunSession.Restore(data, state)), Is.EqualTo(3));

            state = new RunState(1, RunPhase.Battle, 2, 1000, 1000, 2,
                new[] { new OwnedAugment("aug_cleave", 1, 0, 2), new OwnedAugment("aug_heal", 1, 1, 3) }, null, null, Picks(2, "aug_cleave", "aug_heal"));
            Assert.That(CardPicker.Replace(RunSession.Restore(data, state)), Is.EqualTo(3), "same level, the common heal goes");
        }

        /// <summary>
        /// 손으로 만든 런 기록으로 카드 숫자의 산식을 본다. 회복은 3택 0 에서 처음 나온 런 넷(고름 2: 승, 패 / 안 고름 2: 패, 패)과
        /// 3택 1 에서 처음 나온 런 둘(고름 1: 승 / 안 고름 1: 승)이다.
        /// </summary>
        [Test]
        public void CardSummary_JoinsTheSameOfferNumbersOnly()
        {
            RunResult Run(int seed, bool won, params (int Index, string[] Ids, int Picked)[] offers)
            {
                var run = new RunResult { Seed = seed, Outcome = won ? Outcome.Win : Outcome.Lose, LostAt = won ? (int?)null : 5 };
                foreach (var offer in offers) run.Offers.Add(new OfferRecord(offer.Ids, new RunPick(offer.Index, offer.Ids[offer.Picked], 1, null)));
                if (offer(run, "aug_heal")) run.Uses["aug_heal"] = 3;
                return run;
            }

            bool offer(RunResult run, string id) => run.Offers.Any(o => o.PickedId == id);
            var heal = new[] { "aug_heal", "aug_atk_training", "aug_hp_training" };
            var other = new[] { "aug_venom", "aug_atk_training", "aug_hp_training" };
            var runs = new[]
            {
                Run(1, true, (0, heal, 0)),
                Run(2, false, (0, heal, 0), (1, heal, 0)),
                Run(3, false, (0, heal, 1)),
                Run(4, false, (0, heal, 2)),
                Run(5, true, (0, other, 0), (1, heal, 0)),
                Run(6, true, (0, other, 0), (1, heal, 1))
            };
            var card = new CardSummary(Data().Catalog["aug_heal"], runs);

            Assert.That(card.Offered, Is.EqualTo(7));
            Assert.That(card.Picked, Is.EqualTo(4));
            Assert.That(card.RunsPicked, Is.EqualTo(3));
            Assert.That(card.WinIfPicked, Is.EqualTo(2.0 / 3).Within(1e-9));
            Assert.That(card.UsesPerRun, Is.EqualTo(3.0).Within(1e-9));
            Assert.That(card.FirstTook, Is.EqualTo(3));
            Assert.That(card.FirstLeft, Is.EqualTo(3));
            // 3택 0: 고름 1/2, 안 고름 0/2, 차 0.5, 무게 1. 3택 1: 고름 1/1, 안 고름 1/1, 차 0, 무게 0.5.
            Assert.That(card.PickEffect, Is.EqualTo(0.5 / 1.5).Within(1e-9));
            Assert.That(card.PickEffectLow, Is.LessThan(card.PickEffect));
            Assert.That(card.PickEffectHigh, Is.GreaterThan(card.PickEffect));

            var never = new CardSummary(Data().Catalog["aug_cleave"], runs);
            Assert.That(never.Offered, Is.EqualTo(0));
            Assert.That(never.PickRate, Is.Null);
            Assert.That(never.PickEffect, Is.Null);
            Assert.That(never.WinIfPicked, Is.Null);
        }

        /// <summary>한쪽 묶음이 빈 3택 번호는 견줄 수 없어 빼고, 남는 번호가 없으면 값이 없다.</summary>
        [Test]
        public void CardSummary_WithoutAPair_HasNoEffect()
        {
            var runs = Enumerable.Range(1, 5).Select(seed =>
            {
                var run = new RunResult { Seed = seed, Outcome = Outcome.Win };
                run.Offers.Add(new OfferRecord(new[] { "aug_cleave", "aug_heal", "aug_venom" }, new RunPick(0, "aug_cleave", 1, null)));
                return run;
            }).ToList();
            var card = new CardSummary(Data().Catalog["aug_cleave"], runs);

            Assert.That(card.PickRate, Is.EqualTo(1.0));
            Assert.That(card.FirstTook, Is.EqualTo(0));
            Assert.That(card.PickEffect, Is.Null);
        }

        [Test]
        public void StepLimit_StopsTheRunAsUnfinished()
        {
            var result = Auto(new RandomPicker(), 3, 1);

            Assert.That(result.Outcome, Is.EqualTo(Outcome.Unfinished));
            Assert.That(result.Battles.Count, Is.EqualTo(1));
            var summary = new RunSummary("random", "auto", Data(), new[] { result });
            Assert.That(summary.Unfinished, Is.EqualTo(1));
            Assert.That(summary.Finished, Is.EqualTo(0));
            Assert.That(summary.WinRate, Is.Null);
        }

        [TestCase(new[] { "--battle", "x.json" }, "--battle cannot be used with --run")]
        [TestCase(new[] { "--policy", "auto" }, "--policy cannot be used with --run")]
        [TestCase(new[] { "--picker", "best" }, "--picker is unknown: best")]
        [TestCase(new[] { "--picker", "grade,grade" }, "--picker has grade twice")]
        [TestCase(new[] { "--format", "xml" }, "--format is unknown: xml")]
        [TestCase(new[] { "--play", "fast" }, "--play is unknown: fast")]
        [TestCase(new[] { "--play", "auto,auto" }, "--play has auto twice")]
        [TestCase(new[] { "--games", "0" }, "--games must be 1 or more")]
        [TestCase(new[] { "--augments", "missing.json" }, "missing.json")]
        public void Arguments_AreChecked(string[] more, string message)
        {
            var run = Cli(new[] { "--run", RunFile }.Concat(more).ToArray());

            Assert.That(run.Code, Is.EqualTo(1));
            Assert.That(run.Out, Is.Empty);
            Assert.That(run.Err, Does.Contain(message));
        }

        [Test]
        public void MissingRunFile_IsAnError()
        {
            var run = Cli("--run", "nope/run.json");

            Assert.That(run.Code, Is.EqualTo(1));
            Assert.That(run.Err, Does.Contain("nope/run.json"));
        }

        private static string Describe(RunResult run) =>
            run.Outcome + " " + string.Join(";", run.Battles.Select(battle => battle.Seed + ":" + battle.Outcome + ":" + battle.Rounds + ":" + battle.HpLeft)) + " " +
            string.Join(";", run.Offers.Select(offer => string.Join(",", offer.Ids) + ">" + offer.Picked + ":" + offer.Replaced));
    }
}
