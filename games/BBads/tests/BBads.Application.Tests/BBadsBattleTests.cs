using System.Linq;
using BBads.Application.Configuration;
using BBads.Application.Session;
using BBads.Domain;
using NUnit.Framework;

namespace BBads.Application.Tests
{
    public sealed class BBadsBattleTests
    {
        [Test]
        public void AllCampaignAndEndlessWavesUseKnownUnitsAndShopItemsUseKnownFootprints()
        {
            BBadsContent content = BBadsContent.Load();
            var enemies = content.Scenario.EnemySpawns.Select(row => new EnemySpawn(row.Time, row.EnemyId, new System.Numerics.Vector2(row.X, row.Y)));
            for (int index = 1; index <= BBadsCampaignRules.EndlessStartStage + 5; index++)
            {
                BBadsStageDefinition stage = BBadsCampaignRules.GetStage(index);
                var waves = BBadsCampaignWaves.Build(stage, enemies);
                Assert.That(waves.Select(spawn => spawn.Time).Distinct().Count(), Is.EqualTo(stage.WaveCount));
                foreach (var spawn in waves)
                    Assert.That(content.Unit(spawn.UnitId).Camp, Is.EqualTo(BBadsUnitCamp.Enemy));
                if (stage.IsBossStage)
                    Assert.That(waves.Count(spawn => spawn.UnitId == stage.BossUnitId), Is.EqualTo(1));
            }

            foreach (var item in BBadsCampaignRules.GetAllShopItems())
            {
                for (int level = 1; level <= BBadsCampaignRules.MaxEvolutionTier; level++)
                {
                    string id = BBadsContent.ResolveShopItem(new BBadsOwnedItem(1, item.Id, level, false));
                    Assert.That(content.Footprint(id).Cells, Is.Not.Empty);
                }
            }
        }

        [Test]
        public void PairPreparationWaitsForStartAndInvalidDropsPreserveTheCard()
        {
            var campaign = BBadsCampaignSession.CreateInMemory();
            campaign.StartRun();
            using var battle = new BBadsBattle(BBadsContent.Load(), campaign, arrangePair: true);
            var fish = battle.Backpack.Cards.Single(card => card.Item.Id == "Fish1");
            var cat = battle.Backpack.Cards.Single(card => card.Item.Id == "CatRocket1");
            Assert.That(battle.Backpack.Drop(fish, new GridCell(2, 1)), Is.True);
            Assert.That(battle.Backpack.Drop(cat, new GridCell(4, 1)), Is.True);
            Assert.That(battle.Backpack.HasConnectedCat, Is.False);
            Assert.That(battle.Backpack.Drop(cat, new GridCell(2, 1)), Is.False);
            Assert.That(cat.Placement.Anchor, Is.EqualTo(new GridCell(4, 1)));
            battle.Tick(15f);
            Assert.That(battle.Elapsed, Is.Zero);
            Assert.That(battle.Backpack.Drop(cat, new GridCell(3, 1)), Is.True);
            Assert.That(battle.Backpack.HasConnectedCat, Is.True);
            battle.Start();
            for (int i = 0; i < 600; i++) battle.Tick(1f / 60f);
            Assert.That(battle.FriendlySpawns, Is.GreaterThan(0));
            Assert.That(battle.EnemySpawns, Is.Zero);
        }

        [Test]
        public void SkippingPreparationRestoresTheOriginalDropSchedule()
        {
            var campaign = BBadsCampaignSession.CreateInMemory();
            campaign.StartRun();
            using var battle = new BBadsBattle(BBadsContent.Load(), campaign, arrangePair: true);
            battle.Start(skipLayout: true);
            Assert.That(battle.Backpack.Cards, Is.Empty);
            for (int i = 0; i < 620; i++) battle.Tick(1f / 60f);
            Assert.That(battle.Backpack.At(new GridCell(3, 2)).Item.Id, Is.EqualTo("Fish1"));
            Assert.That(battle.Backpack.At(new GridCell(4, 1)).Item.Id, Is.EqualTo("CatRocket1"));
        }
    }
}
