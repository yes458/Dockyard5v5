using NUnit.Framework;

namespace FpsTraining.Tests
{
    /// <summary>b24 outline relation rules (zihao 2026-12-19:
    /// teammates must have NO outline, only enemies get the red rim).
    /// The property that matters in play: a visible rim always means
    /// opponent, whatever the setting, side swap or spectate state.</summary>
    public sealed class OutlineLogicTests
    {
        [Test]
        public void RelationIsRelativeToLocalTeam()
        {
            // MatchTeam Alpha=0, Bravo=1.
            Assert.AreEqual(OutlineRelation.Ally,
                OutlineLogic.RelationFor(0, 0));
            Assert.AreEqual(OutlineRelation.Enemy,
                OutlineLogic.RelationFor(1, 0));
            // Side swap / spectating from the other team flips both.
            Assert.AreEqual(OutlineRelation.Enemy,
                OutlineLogic.RelationFor(0, 1));
            Assert.AreEqual(OutlineRelation.Ally,
                OutlineLogic.RelationFor(1, 1));
        }

        [Test]
        public void EnemyShowsOnlyWhenSettingOnAndAlive()
        {
            Assert.IsTrue(OutlineLogic.ShouldShow(
                OutlineRelation.Enemy, true, true));
            Assert.IsFalse(OutlineLogic.ShouldShow(
                OutlineRelation.Enemy, false, true));
            Assert.IsFalse(OutlineLogic.ShouldShow(
                OutlineRelation.Enemy, true, false));
            Assert.IsFalse(OutlineLogic.ShouldShow(
                OutlineRelation.Enemy, false, false));
        }

        [Test]
        public void AllyNeverShowsWhateverTheSetting()
        {
            Assert.IsFalse(OutlineLogic.ShouldShow(
                OutlineRelation.Ally, true, true));
            Assert.IsFalse(OutlineLogic.ShouldShow(
                OutlineRelation.Ally, false, true));
            Assert.IsFalse(OutlineLogic.ShouldShow(
                OutlineRelation.Ally, true, false));
        }
    }
}
