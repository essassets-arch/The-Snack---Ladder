using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using SnackAndLadder.Board;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.Tests.EditMode
{
    public sealed class BoardGeometryTests
    {
        [Test]
        public void ZigzagMapping_Has100UniqueBijectiveSquares()
        {
            var visited = new HashSet<Vector2Int>();
            for (int sq = 1; sq <= 100; sq++)
            {
                Vector2Int grid = BoardGeometry.SquareToGrid(sq);
                Assert.IsTrue(visited.Add(grid), $"Duplicate grid cell {grid} at square {sq}");
                int back = BoardGeometry.GridToSquare(grid.x, grid.y);
                Assert.AreEqual(sq, back, $"Inverse mapping mismatch at square {sq}");
            }

            Assert.AreEqual(100, visited.Count);
            Assert.AreEqual(new Vector2Int(0, 0), BoardGeometry.SquareToGrid(1), "Square 1 must be bottom-left (0,0)");
            Assert.AreEqual(new Vector2Int(9, 0), BoardGeometry.SquareToGrid(10), "Square 10 must be bottom-right (9,0)");
            Assert.AreEqual(new Vector2Int(9, 1), BoardGeometry.SquareToGrid(11), "Square 11 must zigzag upward at (9,1)");
            Assert.AreEqual(new Vector2Int(0, 1), BoardGeometry.SquareToGrid(20), "Square 20 must end row 1 at (0,1)");
            Assert.AreEqual(new Vector2Int(0, 9), BoardGeometry.SquareToGrid(100), "Square 100 must be top-left (0,9)");
        }

        [Test]
        public void ClassicBoardConfig_MatchesExactSection5LaddersAndSnakes()
        {
            BoardConfigData cfg = BoardConfigData.CreateClassicDefault();
            Assert.IsTrue(GameRules.ValidateBoardConfig(cfg, out string err), err);
            Assert.AreEqual(9, cfg.Ladders.Count);
            Assert.AreEqual(9, cfg.Snakes.Count);

            // All 5 original Section 5 ladders + 4 balanced new ladders
            AssertLink(cfg, 4, 18);
            AssertLink(cfg, 9, 31);
            AssertLink(cfg, 21, 42);
            AssertLink(cfg, 25, 57);
            AssertLink(cfg, 38, 59);
            AssertLink(cfg, 51, 72);
            AssertLink(cfg, 64, 85);
            AssertLink(cfg, 71, 91);
            AssertLink(cfg, 80, 99);

            // All 5 original Section 5 snakes + 4 balanced new snakes
            AssertLink(cfg, 17, 7);
            AssertLink(cfg, 33, 14);
            AssertLink(cfg, 46, 26);
            AssertLink(cfg, 54, 34);
            AssertLink(cfg, 62, 19);
            AssertLink(cfg, 87, 49);
            AssertLink(cfg, 93, 73);
            AssertLink(cfg, 95, 75);
            AssertLink(cfg, 98, 78);

            // Ensure all 36 start & end endpoints across all 18 links are strictly distinct
            var allEndpoints = new HashSet<int>();
            foreach (var l in cfg.Ladders)
            {
                Assert.IsTrue(allEndpoints.Add(l.StartSquare), $"Duplicate endpoint {l.StartSquare}");
                Assert.IsTrue(allEndpoints.Add(l.EndSquare), $"Duplicate endpoint {l.EndSquare}");
            }
            foreach (var s in cfg.Snakes)
            {
                Assert.IsTrue(allEndpoints.Add(s.StartSquare), $"Duplicate endpoint {s.StartSquare}");
                Assert.IsTrue(allEndpoints.Add(s.EndSquare), $"Duplicate endpoint {s.EndSquare}");
            }
            Assert.AreEqual(36, allEndpoints.Count);
        }

        [Test]
        public void MultiTokenOffsets_KeepAllFourTokensDistinctWithinCell()
        {
            for (int count = 2; count <= 4; count++)
            {
                var positions = new Vector3[count];
                for (int slot = 0; slot < count; slot++)
                {
                    BoardGeometry.GetTokenSlotLayout(slot, count, 1.0f, out positions[slot], out float scale);
                    Assert.Greater(scale, 0.5f);
                    Assert.LessOrEqual(Mathf.Abs(positions[slot].x), 0.35f);
                    Assert.LessOrEqual(Mathf.Abs(positions[slot].y), 0.35f);
                }

                for (int i = 0; i < count; i++)
                {
                    for (int j = i + 1; j < count; j++)
                    {
                        float dist = Vector3.Distance(positions[i], positions[j]);
                        Assert.Greater(dist, 0.25f, $"Tokens {i} & {j} overlap when {count} occupy one cell.");
                    }
                }
            }
        }

        [Test]
        public void SnakeCurve_HasExactEndpoints_AndExpressiveDualSidedSCurve()
        {
            Vector3 head = BoardGeometry.GetCellLocalCenter(95);
            Vector3 tail = BoardGeometry.GetCellLocalCenter(75);
            Vector3 p0 = BoardGeometry.EvaluateSnakeCurve(head, tail, 0f, 0.48f, 1f);
            Vector3 p1 = BoardGeometry.EvaluateSnakeCurve(head, tail, 1f, 0.48f, 1f);
            Assert.IsFalse(float.IsNaN(p0.x) || float.IsNaN(p0.y) || float.IsNaN(p0.z), "t=0 produced NaN");
            Assert.IsFalse(float.IsNaN(p1.x) || float.IsNaN(p1.y) || float.IsNaN(p1.z), "t=1 produced NaN");
            Assert.Less(Vector3.Distance(head, p0), 0.0001f);
            Assert.Less(Vector3.Distance(tail, p1), 0.0001f);

            float maxRight = 0f;
            float maxLeft = 0f;
            for (int i = 0; i <= 96; i++)
            {
                float t = i / 96f;
                Vector3 pt = BoardGeometry.EvaluateSnakeCurve(head, tail, t, 0.48f, 1f);
                Assert.IsFalse(float.IsNaN(pt.x) || float.IsNaN(pt.y) || float.IsNaN(pt.z), $"NaN at t={t}");
                float dx = pt.x - head.x;
                if (dx > maxRight) maxRight = dx;
                if (-dx > maxLeft) maxLeft = -dx;
            }
            Assert.Greater(maxRight, 0.35f, "Snake S-curve should bend prominently to one side.");
            Assert.Greater(maxLeft, 0.35f, "Snake S-curve should bend prominently to the opposite side.");
        }

        private static void AssertLink(BoardConfigData cfg, int start, int expectedEnd)
        {
            Assert.IsTrue(cfg.TryGetLinkAt(start, out BoardLinkData link, out _), $"Missing link at {start}");
            Assert.AreEqual(expectedEnd, link.EndSquare, $"Link at {start} expected end {expectedEnd}");
        }
    }
}
