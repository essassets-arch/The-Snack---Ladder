using System;
using NUnit.Framework;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.Tests.EditMode
{
    public sealed class GameRulesTests
    {
        private BoardConfigData _classic;

        [SetUp]
        public void SetUp()
        {
            _classic = BoardConfigData.CreateClassicDefault();
        }

        [Test]
        public void NormalMove_AdvancesAndSwitchesTurnWithoutExtraTurnOnSix()
        {
            // Rolling 6 from square 1 -> 7, MUST advance turn (no extra turn on 6 per Section 7)
            TurnResolutionResult res = GameRules.ResolveMove(0, 1, 6, 4, _classic);
            Assert.AreEqual(7, res.LandedSquare);
            Assert.AreEqual(7, res.FinalSquare);
            Assert.IsFalse(res.Overshot);
            Assert.AreEqual(LinkType.None, res.TriggeredLinkType);
            Assert.IsFalse(res.IsWinner);
            Assert.AreEqual(1, res.NextTurnIndex);
        }

        [Test]
        public void LandingOnLadder_ClimbsUpwardOnce()
        {
            // Start at 1, roll 3 -> lands on 4 -> ladder climbs to 18
            TurnResolutionResult res = GameRules.ResolveMove(0, 1, 3, 2, _classic);
            Assert.AreEqual(4, res.LandedSquare);
            Assert.AreEqual(18, res.FinalSquare);
            Assert.AreEqual(LinkType.Ladder, res.TriggeredLinkType);
            Assert.AreEqual(1, res.NextTurnIndex);
        }

        [Test]
        public void LandingOnSnake_SlidesDownwardOnce()
        {
            // Start at 50, roll 4 -> lands on 54 -> snake slides to 34
            TurnResolutionResult res = GameRules.ResolveMove(1, 50, 4, 2, _classic);
            Assert.AreEqual(54, res.LandedSquare);
            Assert.AreEqual(34, res.FinalSquare);
            Assert.AreEqual(LinkType.Snake, res.TriggeredLinkType);
            Assert.AreEqual(0, res.NextTurnIndex);
        }

        [Test]
        public void ExactLandingOn100_WinsImmediately()
        {
            TurnResolutionResult res = GameRules.ResolveMove(2, 96, 4, 4, _classic);
            Assert.AreEqual(100, res.FinalSquare);
            Assert.IsTrue(res.IsWinner);
            Assert.IsFalse(res.Overshot);
        }

        [Test]
        public void Overshooting100_KeepsPlayerInPlaceAndAdvancesTurn()
        {
            TurnResolutionResult res = GameRules.ResolveMove(0, 98, 5, 3, _classic);
            Assert.IsTrue(res.Overshot);
            Assert.AreEqual(98, res.FinalSquare);
            Assert.IsFalse(res.IsWinner);
            Assert.AreEqual(1, res.NextTurnIndex);
        }

        [Test]
        public void InvalidDiceOrSquare_ThrowsArgumentOutOfRange()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => GameRules.ResolveMove(0, 1, 0, 2, _classic));
            Assert.Throws<ArgumentOutOfRangeException>(() => GameRules.ResolveMove(0, 1, 7, 2, _classic));
            Assert.Throws<ArgumentOutOfRangeException>(() => GameRules.ResolveMove(0, 0, 3, 2, _classic));
            Assert.Throws<ArgumentOutOfRangeException>(() => GameRules.ResolveMove(0, 1, 3, 5, _classic));
        }
    }
}
