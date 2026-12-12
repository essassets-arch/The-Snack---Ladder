using NUnit.Framework;
using SnackAndLadder.AI;
using SnackAndLadder.Board;
using SnackAndLadder.Core;

namespace SnackAndLadder.Tests.EditMode
{
    public sealed class AIControllerTests
    {
        [Test]
        public void AllDifficulties_ProduceValidOneToSixDiceAndExpectedLadderTrend()
        {
            BoardConfigData classic = BoardConfigData.CreateClassicDefault();
            // From square 1, rolling 3 lands on ladder 4->18
            const int samples = 3000;
            int easyLadderHits = 0;
            int medLadderHits = 0;
            int hardLadderHits = 0;

            var rng = new System.Random(42);
            for (int i = 0; i < samples; i++)
            {
                int e = AIPlayerController.ComputeAIDiceRoll(1, AIDifficulty.Easy, classic, null, () => rng.NextDouble());
                int m = AIPlayerController.ComputeAIDiceRoll(1, AIDifficulty.Medium, classic, null, () => rng.NextDouble());
                int h = AIPlayerController.ComputeAIDiceRoll(1, AIDifficulty.Hard, classic, null, () => rng.NextDouble());

                Assert.That(e, Is.InRange(1, 6));
                Assert.That(m, Is.InRange(1, 6));
                Assert.That(h, Is.InRange(1, 6));

                if (e == 3) easyLadderHits++;
                if (m == 3) medLadderHits++;
                if (h == 3) hardLadderHits++;
            }

            Assert.Less(easyLadderHits, medLadderHits, "Easy AI should hit ladder slightly less often than Medium.");
            Assert.Greater(hardLadderHits, medLadderHits, "Hard AI should hit ladder slightly more often than Medium.");
        }
    }
}
