// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CaeGlobals;

namespace CaeMesh
{
    /// <summary>
    /// Splits a plane face by straight cuts into patches each of which is meshed by a lattice of SubmapMapping, when it
    /// has no hole, or as an annulus between its outer cycle and its one hole. A region of the face that is no good
    /// patch is split by one move, which adds one cut or the spokes of one concave arc, and the regions it leaves are
    /// split on their own, by the same search, the solution of every region kept once found. The moves are cuts from a
    /// reflex vertex along its edges and across them, spokes along the normals of a concave arc at points of equal turn
    /// and from the arc to a corner its normal passes, separators across the gap between two holes, cuts along the
    /// normal at a vertex where an arc meets a line, and chords across a neck of the region. Of the solutions of a
    /// region whose worst corner is within MinQualityTolerance of the best one, the one is taken whose lattices take
    /// the fewest quarter turns along the edges of the face, then, within MeanQualityTolerance, the one with the best
    /// corners in the mean, then the one with the fewest cuts, the shortest cuts and the most cuts ending at a
    /// vertex. Neither this choice nor the lattice of a patch depends on the order in which the loops, the
    /// moves or the turns of a lattice are listed.
    /// </summary>
    public class PatchPartition
    {
        // Variables
        private readonly double[][][][] _loops;
        private readonly Dictionary<string, PatchSolution> _solutions;
        private readonly HashSet<string> _solving;
        private readonly Dictionary<string, PatchEvaluation> _evaluations;
        private int _evaluationsAtStart;
        /// <summary>
        /// The least interior angle of a vertex a cut starts at as at a reflex vertex.
        /// </summary>
        public const double MinReflexAngleDeg = 190;
        /// <summary>
        /// The least angle between a cut and the edge it ends inside.
        /// </summary>
        public const double MinCutAngleDeg = 40;
        /// <summary>
        /// A cut that meets the loop nearer to a node than this share of its length ends at the node.
        /// </summary>
        public const double SnapShare = 0.1;
        /// <summary>
        /// The least turn of a concave arc that spokes start from.
        /// </summary>
        public const double MinConcaveTurnDeg = 60;
        /// <summary>
        /// The largest difference between the turn of a piece and the quarter turns the lattice takes along it.
        /// </summary>
        public const double MaxEdgeTurnDeviationDeg = 100;
        public const double MinQualityTolerance = 0.05;
        public const double MinPatchQuality = 0.5;
        public const double MinPatchMeanQuality = 0.85;
        /// <summary>
        /// The largest ratio of the largest to the smallest quad of a trial grid by their areas: elements grade from
        /// a hole or an arc to the edges around them.
        /// </summary>
        public const double MaxPatchSizeRatio = 9;
        /// <summary>
        /// The largest ratio between the lengths of the sides of a lattice that run one way and of those that run back.
        /// </summary>
        public const double MaxPatchLengthRatio = 2.5;
        /// <summary>
        /// The largest ratio of the largest to the smallest quad of the trial grid of an annulus by their areas, whose
        /// elements grow from the hole outwards.
        /// </summary>
        public const double MaxAnnulusSizeRatio = 16;
        private const int NumOfAnnulusSmoothings = 20;
        /// <summary>
        /// A region whose own grid is at least this good is not split.
        /// </summary>
        public const double GoodPatchQuality = 0.85;
        public const int MaxDepth = 8;
        /// <summary>
        /// The most regions tried for the halves of a face split along a mirror line, and again for the face as a
        /// whole. Over the model corpus 300 keeps every plan a face is meshed by but two of seven loops and a worst
        /// corner of 0.54, which took 3000 and three quarters of a minute.
        /// </summary>
        public const int MaxNumOfEvaluations = 300;
        private const int MaxNumOfKnownPlans = 512;
        private static readonly Dictionary<string, PatchPlan> _knownPlans = new Dictionary<string, PatchPlan>();
        public const int MaxNumOfLoopEdges = 64;
        private const double MeanQualityTolerance = 0.01;
        private const double StraightToleranceDeg = 20;
        private const double TangentToleranceDeg = 20;
        private const double MaxCornerDeviationDeg = 20;
        private const double MaxNeckRatio = 0.5;
        private const int MaxNumOfNecks = 6;
        private const int MaxNumOfMoves = 32;
        private const int MaxNumOfTrialGrids = 6;
        private const int MaxNumOfAssignments = 4000;
        private const int NumOfAnnulusDivisions = 48;
        /// <summary>
        /// The most boundary nodes of a trial lattice: an outline that closes only on a finer step is no good patch.
        /// </summary>
        private const int MaxNumOfTrialBoundaryNodes = 160;
        private const int NumOfTrialDivisions = 32;
        private const int NumOfTrialSweeps = 10;
        private const double DirectionToleranceDeg = 1;
        private const double Epsilon = 1E-9;
        private const int ChoiceDigits = 6;
        private const double CornerCountTolerance = 0.1;
        private const int CutLengthDigits = 4;
        private const int SolutionQualityDigits = 3;
        private const double CanonicalLengthShare = 1E-4;


        // Constructors
        private PatchPartition(double[][][][] loops)
        {
            _loops = loops;
            _solutions = new Dictionary<string, PatchSolution>();
            _solving = new HashSet<string>();
            _evaluations = new Dictionary<string, PatchEvaluation>();
        }


        // Methods
        /// <summary>
        /// The best plan for the face of the loops, each a list of the polylines of its edges in the plane of the face,
        /// the outer loop first and counterclockwise, the holes clockwise; null when no plan covers the face.
        /// </summary>
        public static PatchPlan Partition(double[][][][] loops)
        {
            if (loops.Length == 0 || loops.Sum(loop => loop.Length) > MaxNumOfLoopEdges) return null;
            foreach (var loop in loops)
            {
                foreach (var polyline in loop)
                {
                    if (polyline.Length < 2 || !(PatchPiece.GetLength(polyline) > Epsilon)) return null;
                }
            }
            if (DoLoopsTouch(loops)) return null;
            // A face is asked about more than once - for its mesh type, as a shell face and as a sweep source - and
            // its plan depends on its loops alone
            string key = GetLoopsKey(loops);
            PatchPlan known;
            lock (_knownPlans)
            {
                if (_knownPlans.TryGetValue(key, out known)) return known;
            }
            PatchPartition partition = new PatchPartition(loops);
            PatchPlan plan = partition.Run();
            lock (_knownPlans)
            {
                if (_knownPlans.Count >= MaxNumOfKnownPlans) _knownPlans.Clear();
                _knownPlans[key] = plan;
            }
            return plan;
        }
        private static string GetLoopsKey(double[][][][] loops)
        {
            StringBuilder key = new StringBuilder();
            foreach (var loop in loops)
            {
                key.Append('L');
                foreach (var polyline in loop)
                {
                    key.Append('E');
                    foreach (var point in polyline)
                        key.Append(point[0].ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                           .Append(point[1].ToString("R", CultureInfo.InvariantCulture)).Append(' ');
                }
            }
            return key.ToString();
        }
        /// <summary>
        /// Whether a hole comes nearer to another loop than a thousandth of the size of the face, as a circle touching
        /// the outer loop does: no patch takes the cusp between them.
        /// </summary>
        private static bool DoLoopsTouch(double[][][][] loops)
        {
            double[][] points = loops.SelectMany(loop => loop).SelectMany(polyline => polyline).ToArray();
            double size = 0;
            for (int d = 0; d < 2; d++)
            {
                double range = points.Max(point => point[d]) - points.Min(point => point[d]);
                size = Math.Max(size, range);
            }
            double tolerance = 1E-3 * size;
            for (int h = 1; h < loops.Length; h++)
            {
                double[][] hole = loops[h].SelectMany(polyline => polyline).ToArray();
                for (int l = 0; l < loops.Length; l++)
                {
                    if (l == h) continue;
                    foreach (var polyline in loops[l])
                    {
                        for (int i = 1; i < polyline.Length; i++)
                        {
                            foreach (var point in hole)
                            {
                                if (GetSegmentDistance(polyline[i - 1], polyline[i], point) < tolerance) return true;
                            }
                        }
                    }
                }
            }
            return false;
        }
        private static double GetSegmentDistance(double[] a, double[] b, double[] point)
        {
            double x = b[0] - a[0];
            double y = b[1] - a[1];
            double lengthSquared = x * x + y * y;
            double t = lengthSquared > 0 ? ((point[0] - a[0]) * x + (point[1] - a[1]) * y) / lengthSquared : 0;
            t = Math.Max(0, Math.Min(1, t));
            return PatchPiece.GetDistance(new double[] { a[0] + t * x, a[1] + t * y }, point);
        }
        private PatchPlan Run()
        {
            PatchGraph graph = new PatchGraph(_loops);
            List<PatchRegion> regions = graph.GetRegions();
            if (regions.Count != 1 || regions[0].Holes.Count != _loops.Length - 1) return null;
            // A face that is its own mirror image is split along its mirror line first, and the cuts of one half are
            // mirrored onto the other
            List<PatchCut> cuts = null;
            double[][] mirrorLine = null;
            foreach (var line in PatchSymmetry.FindLines(_loops).Take(2))
            {
                cuts = GetSymmetricCuts(graph, line);
                if (cuts == null) continue;
                mirrorLine = line;
                break;
            }
            if (cuts == null)
            {
                _evaluationsAtStart = _evaluations.Count;
                PatchSolution solution = Solve(graph, regions[0], 0);
                if (solution == null) return null;
                cuts = solution.Cuts;
            }
            //
            PatchGraph final = new PatchGraph(_loops);
            foreach (var cut in cuts)
            {
                if (!final.AddCut(cut)) return null;
            }
            PatchRegion[] finalRegions = final.GetRegions().ToArray();
            PatchEvaluation[] evaluations = finalRegions.Select(Evaluate).ToArray();
            if (evaluations.Any(evaluation => evaluation == null)) return null;
            double area = finalRegions.Sum(region => region.Area);
            double minQuality = evaluations.Min(evaluation => evaluation.MinQuality);
            double meanQuality = 0;
            for (int i = 0; i < finalRegions.Length; i++)
                meanQuality += evaluations[i].MeanQuality * finalRegions[i].Area / area;
            return new PatchPlan(final, finalRegions, evaluations, minQuality, meanQuality, mirrorLine);
        }
        /// <summary>
        /// The cuts along the mirror line, of the regions on one side of it and their mirror images; null when a
        /// region has no solution or an image of a cut does not lie on the loops.
        /// </summary>
        private List<PatchCut> GetSymmetricCuts(PatchGraph graph, double[][] line)
        {
            List<PatchCut> lineCuts = PatchSymmetry.GetCuts(graph, _loops, line);
            if (lineCuts.Count == 0) return null;
            PatchGraph halves = graph.Clone();
            if (lineCuts.Any(cut => !halves.AddCut(cut))) return null;
            List<PatchCut> cuts = new List<PatchCut>(lineCuts);
            List<PatchCut> halfCuts = new List<PatchCut>();
            foreach (var region in halves.GetRegions())
            {
                double[][] points = GetClosedPolyline(region.Outer);
                double x = points.Average(point => point[0]) - line[0][0];
                double y = points.Average(point => point[1]) - line[0][1];
                if (line[1][0] * y - line[1][1] * x < 0) continue;
                PatchSolution solution = Solve(halves, region, 1);
                if (solution == null) return null;
                halfCuts.AddRange(solution.Cuts);
            }
            cuts.AddRange(halfCuts);
            foreach (var cut in halfCuts)
            {
                PatchCut image = PatchSymmetry.Mirror(graph, _loops, line, cut);
                if (image == null) return null;
                cuts.Add(image);
            }
            PatchGraph check = graph.Clone();
            if (cuts.Any(cut => !check.AddCut(cut))) return null;
            if (check.GetRegions().Any(region => Evaluate(region) == null)) return null;
            return cuts;
        }
        private bool IsOverBudget
        {
            get
            {
                return _evaluations.Count - _evaluationsAtStart > MaxNumOfEvaluations;
            }
        }
        private PatchSolution Solve(PatchGraph graph, PatchRegion region, int depth)
        {
            PatchSolution best;
            if (_solutions.TryGetValue(region.Key, out best)) return best;
            if (!_solving.Add(region.Key)) return null;
            bool isWholeFace = depth == 0;
            PatchEvaluation direct = isWholeFace ? null : Evaluate(region);
            List<PatchSolution> candidates = new List<PatchSolution>();
            if (direct != null)
                candidates.Add(new PatchSolution(new List<PatchCut>(), direct.MinQuality, direct.MeanQuality, region.Area,
                                                 GetNumOfEdgeTurns(region, direct)));
            if (depth < MaxDepth && !(direct != null && direct.MinQuality >= GoodPatchQuality))
            {
                HashSet<string> otherKeys = new HashSet<string>(graph.GetRegions().Select(other => other.Key));
                otherKeys.Remove(region.Key);
                List<List<PatchCut>> moves = GetMoves(graph, region);
                foreach (var move in moves)
                {
                    if (IsOverBudget) break;
                    PatchGraph next = graph.Clone();
                    if (move.Any(cut => !next.AddCut(cut))) continue;
                    List<PatchRegion> parts = next.GetRegions().Where(part => !otherKeys.Contains(part.Key)).ToList();
                    if (parts.Count < 2) continue;
                    double partsArea = parts.Sum(part => part.Area);
                    if (Math.Abs(partsArea - region.Area) > 1E-6 * Math.Abs(region.Area)) continue;
                    List<PatchCut> cuts = new List<PatchCut>(move);
                    double minQuality = 1;
                    double meanQuality = 0;
                    int numOfEdgeTurns = 0;
                    bool solved = true;
                    foreach (var part in parts)
                    {
                        PatchSolution partSolution = Solve(next, part, depth + 1);
                        if (partSolution == null)
                        {
                            solved = false;
                            break;
                        }
                        cuts.AddRange(partSolution.Cuts);
                        minQuality = Math.Min(minQuality, partSolution.MinQuality);
                        meanQuality += partSolution.MeanQuality * part.Area / partsArea;
                        numOfEdgeTurns += partSolution.NumOfEdgeTurns;
                    }
                    if (!solved) continue;
                    candidates.Add(new PatchSolution(cuts, minQuality, meanQuality, region.Area, numOfEdgeTurns));
                }
            }
            best = GetBest(graph, candidates);
            _solving.Remove(region.Key);
            _solutions[region.Key] = best;
            return best;
        }
        /// <summary>
        /// The solution taken of those found for a region, whatever order they were found in: of those whose worst
        /// corner is within MinQualityTolerance of the best one the ones with the fewest quarter turns along the edges,
        /// of these the ones whose mean is within MeanQualityTolerance of the best one, of these the ones with the
        /// fewest cuts, and of these the one with the better worst corner and the better mean, to three digits, the
        /// shorter cuts and the more cuts that end at a vertex.
        /// </summary>
        private static PatchSolution GetBest(PatchGraph graph, List<PatchSolution> candidates)
        {
            if (candidates.Count == 0) return null;
            double minQuality = candidates.Max(candidate => candidate.MinQuality) - MinQualityTolerance;
            List<PatchSolution> kept = candidates.Where(candidate => candidate.MinQuality >= minQuality).ToList();
            int numOfEdgeTurns = kept.Min(candidate => candidate.NumOfEdgeTurns);
            kept = kept.Where(candidate => candidate.NumOfEdgeTurns == numOfEdgeTurns).ToList();
            double meanQuality = kept.Max(candidate => candidate.MeanQuality) - MeanQualityTolerance;
            kept = kept.Where(candidate => candidate.MeanQuality >= meanQuality).ToList();
            int numOfCuts = kept.Min(candidate => candidate.Cuts.Count);
            double size = graph.CadLengths.Sum();
            return kept.Where(candidate => candidate.Cuts.Count == numOfCuts)
                       .OrderByDescending(candidate => Math.Round(candidate.MinQuality, SolutionQualityDigits))
                       .ThenByDescending(candidate => Math.Round(candidate.MeanQuality, SolutionQualityDigits))
                       .ThenBy(candidate => Math.Round(candidate.Cuts.Sum(cut =>
                                   PatchPiece.GetDistance(graph.GetPoint(cut.Start), graph.GetPoint(cut.End))) / size,
                                   CutLengthDigits))
                       .ThenByDescending(candidate => candidate.Cuts.Count(cut => cut.Start.IsVertex) +
                                                      candidate.Cuts.Count(cut => cut.End.IsVertex)).First();
        }
        /// <summary>
        /// The quarter turns the lattice of the region takes along the parts of the edges of the face.
        /// </summary>
        private static int GetNumOfEdgeTurns(PatchRegion region, PatchEvaluation evaluation)
        {
            if (evaluation.IsAnnulus) return 0;
            int numOfEdgeTurns = 0;
            for (int k = 0; k < region.Outer.Length; k++)
            {
                if (!region.Outer[k].IsCut) numOfEdgeTurns += Math.Abs(evaluation.EdgeTurns[k]);
            }
            return numOfEdgeTurns;
        }
        #region Moves  #################################################################################################
        private List<List<PatchCut>> GetMoves(PatchGraph graph, PatchRegion region)
        {
            List<List<PatchCut>> moves = new List<List<PatchCut>>();
            HashSet<string> keys = new HashSet<string>();
            Action<List<PatchCut>> add = move =>
            {
                if (move.Count == 0 || moves.Count >= MaxNumOfMoves) return;
                string key = string.Join("|", move.Select(cut => cut.ToString()).OrderBy(text => text));
                if (keys.Add(key)) moves.Add(move);
            };
            AddHoleSeparators(graph, region, add);
            AddHoleSpokes(graph, region, add);
            AddConcaveArcSpokes(graph, region, add);
            AddReflexCuts(graph, region, add);
            AddTangentNormals(graph, region, add);
            AddNecks(graph, region, add);
            return moves;
        }
        private void AddReflexCuts(PatchGraph graph, PatchRegion region, Action<List<PatchCut>> add)
        {
            foreach (var cycle in region.Cycles)
            {
                for (int k = 0; k < cycle.Length; k++)
                {
                    PatchPiece previous = cycle[(k - 1 + cycle.Length) % cycle.Length];
                    PatchPiece next = cycle[k];
                    int node = next.StartNode;
                    if (node >= graph.NumberOfVertices) continue;
                    double angleDeg = GetAngleDeg(previous, next);
                    if (angleDeg < MinReflexAngleDeg) continue;
                    foreach (var direction in GetCutDirections(previous, next, angleDeg))
                    {
                        PatchCut cut = CastCut(graph, region, next.Start, new PatchPoint(node), direction, node);
                        if (cut != null) add(new List<PatchCut> { cut });
                    }
                }
            }
        }
        private static List<double[]> GetCutDirections(PatchPiece previous, PatchPiece next, double angleDeg)
        {
            double[] incoming = previous.EndTangent;
            double[] outgoing = next.StartTangent;
            double[][] candidates = new double[][]
            {
                incoming,
                new double[] { -outgoing[0], -outgoing[1] },
                new double[] { -incoming[1], incoming[0] },
                new double[] { incoming[1], -incoming[0] },
                new double[] { -outgoing[1], outgoing[0] },
                new double[] { outgoing[1], -outgoing[0] },
            };
            List<double[]> directions = new List<double[]>();
            foreach (var candidate in candidates)
            {
                double fromOutgoingDeg = GetCounterclockwiseAngleDeg(outgoing, candidate);
                if (fromOutgoingDeg < MinCutAngleDeg - DirectionToleranceDeg ||
                    fromOutgoingDeg > angleDeg - MinCutAngleDeg + DirectionToleranceDeg) continue;
                if (directions.Any(direction => GetAngleBetweenDeg(direction, candidate) < DirectionToleranceDeg))
                    continue;
                directions.Add(candidate);
            }
            return directions;
        }
        /// <summary>
        /// The spokes of every concave arc of the region, from the points that divide its turn into parts of at most
        /// about 90 degrees, or from its middle, along its normal into the region, all of them as one move and each on
        /// its own; and the cuts from the point of the arc whose normal passes nearest to a convex corner of the
        /// region to the corner.
        /// </summary>
        private void AddConcaveArcSpokes(PatchGraph graph, PatchRegion region, Action<List<PatchCut>> add)
        {
            foreach (var piece in region.Outer)
            {
                if (piece.IsCut) continue;
                double turnDeg = piece.TurnDeg;
                if (turnDeg > -MinConcaveTurnDeg) continue;
                int numOfParts = Math.Max(1, (int)Math.Ceiling((-turnDeg - 5) / 90));
                List<double> fractions = new List<double>();
                if (numOfParts == 1) fractions.Add(0.5);
                for (int j = 1; j < numOfParts; j++) fractions.Add((double)j / numOfParts);
                List<PatchCut> spokes = new List<PatchCut>();
                foreach (var fraction in fractions)
                {
                    double along = GetAlongAtTurn(piece.Points, fraction);
                    double[] point = PatchPiece.PointAt(piece.Points, along);
                    double[] tangent = GetTangentAt(piece.Points, along);
                    double[] normal = new double[] { -tangent[1], tangent[0] };
                    PatchCut spoke = CastCut(graph, region, point, new PatchPoint(piece.Id, piece.From + along), normal,
                                             -1);
                    if (spoke != null) spokes.Add(spoke);
                }
                if (spokes.Count > 0) add(spokes);
                if (spokes.Count > 1)
                {
                    foreach (var spoke in spokes) add(new List<PatchCut> { spoke });
                }
                // From the arc to a convex corner its normal passes
                PatchPiece[] outer = region.Outer;
                for (int k = 0; k < outer.Length; k++)
                {
                    int node = outer[k].StartNode;
                    if (node >= graph.NumberOfVertices) continue;
                    double angleDeg = GetAngleDeg(outer[(k - 1 + outer.Length) % outer.Length], outer[k]);
                    if (angleDeg > 150) continue;
                    double[] corner = outer[k].Start;
                    double bestDeviation = MaxCornerDeviationDeg;
                    double bestAlong = -1;
                    double along = 0;
                    double[][] points = piece.Points;
                    for (int i = 1; i < points.Length - 1; i++)
                    {
                        along += PatchPiece.GetDistance(points[i - 1], points[i]);
                        if (!(PatchPiece.GetDistance(points[i - 1], points[i + 1]) > 0)) continue;
                        double[] tangent = PatchPiece.GetDirection(points[i - 1], points[i + 1]);
                        double[] normal = new double[] { -tangent[1], tangent[0] };
                        if (!(PatchPiece.GetDistance(points[i], corner) > Epsilon)) continue;
                        double deviation = GetAngleBetweenDeg(normal, PatchPiece.GetDirection(points[i], corner));
                        if (deviation < bestDeviation)
                        {
                            bestDeviation = deviation;
                            bestAlong = along;
                        }
                    }
                    if (bestAlong < 0) continue;
                    double[] start = PatchPiece.PointAt(points, bestAlong);
                    if (DoesSegmentCross(region, start, corner, -1, node)) continue;
                    add(new List<PatchCut> { new PatchCut(new PatchPoint(piece.Id, piece.From + bestAlong),
                                                          new PatchPoint(node)) });
                }
            }
        }
        /// <summary>
        /// For every hole of the region, four spokes from it along its normal, at quarter turns around it from the point
        /// whose normal runs along the longest straight piece of the outer cycle, or at 45 degrees to it, as one move.
        /// </summary>
        private void AddHoleSpokes(PatchGraph graph, PatchRegion region, Action<List<PatchCut>> add)
        {
            PatchPiece longest = region.Outer.Where(piece => Math.Abs(piece.TurnDeg) < StraightToleranceDeg)
                                             .OrderByDescending(piece => piece.Length).FirstOrDefault();
            double frameDeg = 0;
            if (longest != null)
            {
                double[] tangent = PatchPiece.GetDirection(longest.Start, longest.End);
                frameDeg = Math.Atan2(tangent[1], tangent[0]) * 180 / Math.PI;
            }
            foreach (var hole in region.Holes)
            {
                // The points of the hole with the edge and the distance along it of every one
                List<double[]> points = new List<double[]>();
                List<PatchPoint> patchPoints = new List<PatchPoint>();
                foreach (var piece in hole)
                {
                    if (piece.IsCut) continue;
                    double along = 0;
                    for (int i = 0; i < piece.Points.Length - 1; i++)
                    {
                        if (i > 0) along += PatchPiece.GetDistance(piece.Points[i - 1], piece.Points[i]);
                        points.Add(piece.Points[i]);
                        patchPoints.Add(new PatchPoint(piece.Id, piece.From + along));
                    }
                }
                int n = points.Count;
                if (n < 8) continue;
                double[] normalDegs = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double[] tangent = PatchPiece.GetDirection(points[(i - 1 + n) % n], points[(i + 1) % n]);
                    normalDegs[i] = Math.Atan2(tangent[0], -tangent[1]) * 180 / Math.PI;
                }
                foreach (var phaseDeg in new double[] { 0, 45 })
                {
                    List<PatchCut> spokes = new List<PatchCut>();
                    for (int q = 0; q < 4; q++)
                    {
                        double targetDeg = frameDeg + phaseDeg + 90 * q;
                        int best = -1;
                        double bestDeviation = 30;
                        for (int i = 0; i < n; i++)
                        {
                            double deviation = Math.Abs(Math.IEEERemainder(normalDegs[i] - targetDeg, 360));
                            if (deviation < bestDeviation)
                            {
                                bestDeviation = deviation;
                                best = i;
                            }
                        }
                        if (best < 0) break;
                        double angle = normalDegs[best] * Math.PI / 180;
                        PatchCut spoke = CastCut(graph, region, points[best], patchPoints[best],
                                                 new double[] { Math.Cos(angle), Math.Sin(angle) }, -1);
                        if (spoke == null) break;
                        spokes.Add(spoke);
                    }
                    if (spokes.Count == 4) add(spokes);
                }
            }
        }
        /// <summary>
        /// For every hole and the hole nearest to it, the cut through the middle of the gap between them, square to the
        /// line between their centres, from boundary to boundary.
        /// </summary>
        private void AddHoleSeparators(PatchGraph graph, PatchRegion region, Action<List<PatchCut>> add)
        {
            List<PatchPiece[]> holes = region.Holes;
            if (holes.Count < 2) return;
            double[][] centres = holes.Select(GetCentroid).ToArray();
            HashSet<long> pairs = new HashSet<long>();
            for (int i = 0; i < holes.Count; i++)
            {
                int nearest = -1;
                double nearestDistance = double.MaxValue;
                for (int j = 0; j < holes.Count; j++)
                {
                    if (j == i) continue;
                    double distance = PatchPiece.GetDistance(centres[i], centres[j]);
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearest = j;
                    }
                }
                long pair = Math.Min(i, nearest) * 100000L + Math.Max(i, nearest);
                if (!pairs.Add(pair) || !(nearestDistance > Epsilon)) continue;
                double[] a;
                double[] b;
                GetClosestPoints(holes[i], holes[nearest], out a, out b);
                double[] middle = new double[] { 0.5 * (a[0] + b[0]), 0.5 * (a[1] + b[1]) };
                double[] axis = PatchPiece.GetDirection(centres[i], centres[nearest]);
                double[] across = new double[] { -axis[1], axis[0] };
                PatchPoint first = CastPoint(graph, region, middle, across, -1);
                PatchPoint second = CastPoint(graph, region, middle, new double[] { -across[0], -across[1] }, -1);
                if (first == null || second == null) continue;
                add(new List<PatchCut> { new PatchCut(first, second) });
            }
        }
        /// <summary>
        /// The cuts along the normal into the region at a vertex of its outer cycle where an arc meets a line or an arc
        /// smoothly.
        /// </summary>
        private void AddTangentNormals(PatchGraph graph, PatchRegion region, Action<List<PatchCut>> add)
        {
            PatchPiece[] outer = region.Outer;
            for (int k = 0; k < outer.Length; k++)
            {
                PatchPiece previous = outer[(k - 1 + outer.Length) % outer.Length];
                PatchPiece next = outer[k];
                int node = next.StartNode;
                if (node >= graph.NumberOfVertices || previous.IsCut || next.IsCut) continue;
                if (Math.Abs(GetAngleDeg(previous, next) - 180) > TangentToleranceDeg) continue;
                if (Math.Abs(previous.TurnDeg) < MinConcaveTurnDeg / 2 && Math.Abs(next.TurnDeg) < MinConcaveTurnDeg / 2)
                    continue;
                // The tangent at the vertex lies between those of the two chords that meet there, whichever way
                // the region runs past it
                double[] incoming = previous.EndTangent;
                double[] outgoing = next.StartTangent;
                double[] tangent = new double[] { incoming[0] + outgoing[0], incoming[1] + outgoing[1] };
                double length = Math.Sqrt(tangent[0] * tangent[0] + tangent[1] * tangent[1]);
                if (!(length > Epsilon)) continue;
                PatchCut cut = CastCut(graph, region, next.Start, new PatchPoint(node),
                                       new double[] { -tangent[1] / length, tangent[0] / length }, node);
                if (cut != null) add(new List<PatchCut> { cut });
            }
        }
        /// <summary>
        /// The chords between two vertices of the outer cycle of the region that are shorter than MaxNeckRatio of the
        /// shorter way between them around the cycle, the shortest relative to it first.
        /// </summary>
        private void AddNecks(PatchGraph graph, PatchRegion region, Action<List<PatchCut>> add)
        {
            PatchPiece[] outer = region.Outer;
            int n = outer.Length;
            double[] alongs = new double[n + 1];
            for (int k = 0; k < n; k++) alongs[k + 1] = alongs[k] + outer[k].Length;
            double perimeter = alongs[n];
            List<Tuple<double, PatchCut>> necks = new List<Tuple<double, PatchCut>>();
            for (int a = 0; a < n; a++)
            {
                int nodeA = outer[a].StartNode;
                if (nodeA >= graph.NumberOfVertices) continue;
                for (int b = a + 2; b < n; b++)
                {
                    if (a == 0 && b == n - 1) continue;
                    int nodeB = outer[b].StartNode;
                    if (nodeB >= graph.NumberOfVertices || nodeB == nodeA) continue;
                    double[] start = outer[a].Start;
                    double[] end = outer[b].Start;
                    double chord = PatchPiece.GetDistance(start, end);
                    double way = Math.Min(alongs[b] - alongs[a], perimeter - (alongs[b] - alongs[a]));
                    if (!(chord > Epsilon) || chord > MaxNeckRatio * way) continue;
                    double[] direction = PatchPiece.GetDirection(start, end);
                    if (!IsInsideCorner(outer[(a - 1 + n) % n], outer[a], direction)) continue;
                    if (!IsInsideCorner(outer[(b - 1 + n) % n], outer[b], new double[] { -direction[0], -direction[1] }))
                        continue;
                    if (DoesSegmentCross(region, start, end, nodeA, nodeB)) continue;
                    double[] middle = new double[] { 0.5 * (start[0] + end[0]), 0.5 * (start[1] + end[1]) };
                    if (!PatchRegion.Contains(outer, middle) ||
                        region.Holes.Any(hole => PatchRegion.Contains(hole, middle))) continue;
                    necks.Add(new Tuple<double, PatchCut>(chord / way,
                                                         new PatchCut(new PatchPoint(nodeA), new PatchPoint(nodeB))));
                }
            }
            foreach (var neck in necks.OrderBy(neck => neck.Item1).Take(MaxNumOfNecks))
                add(new List<PatchCut> { neck.Item2 });
        }
        /// <summary>
        /// Whether the direction leaves the corner between the pieces into the region at least MinCutAngleDeg from both.
        /// </summary>
        private static bool IsInsideCorner(PatchPiece previous, PatchPiece next, double[] direction)
        {
            double angleDeg = GetAngleDeg(previous, next);
            double fromOutgoingDeg = GetCounterclockwiseAngleDeg(next.StartTangent, direction);
            return fromOutgoingDeg >= MinCutAngleDeg && fromOutgoingDeg <= angleDeg - MinCutAngleDeg;
        }
        private PatchCut CastCut(PatchGraph graph, PatchRegion region, double[] start, PatchPoint startPoint,
                                 double[] direction, int startNode)
        {
            PatchPoint end = CastPoint(graph, region, start, direction, startNode);
            if (end == null) return null;
            if (end.IsVertex && startPoint.IsVertex && end.Vertex == startPoint.Vertex) return null;
            return new PatchCut(startPoint, end);
        }
        /// <summary>
        /// Where the ray from the point first meets a piece of the region that is no cut, at a node of the region
        /// near it; null when it meets a cut, meets a piece at less than MinCutAngleDeg, or meets nothing.
        /// </summary>
        private PatchPoint CastPoint(PatchGraph graph, PatchRegion region, double[] start, double[] direction,
                                     int startNode)
        {
            double tolerance = 1E-6 * Math.Sqrt(Math.Abs(region.Area));
            PatchPiece hitPiece = null;
            double hitDistance = double.MaxValue;
            double hitAlong = 0;
            double[] hitTangent = null;
            foreach (var piece in region.Pieces)
            {
                if (startNode >= 0 && (piece.StartNode == startNode || piece.EndNode == startNode)) continue;
                double[][] points = piece.Points;
                double along = 0;
                for (int i = 1; i < points.Length; i++)
                {
                    double segment = PatchPiece.GetDistance(points[i - 1], points[i]);
                    double s;
                    double t;
                    if (segment > 0 && IntersectRay(start, direction, points[i - 1], points[i], out s, out t) &&
                        s > tolerance && s < hitDistance)
                    {
                        hitPiece = piece;
                        hitDistance = s;
                        hitAlong = along + t * segment;
                        hitTangent = PatchPiece.GetDirection(points[i - 1], points[i]);
                    }
                    along += segment;
                }
            }
            if (hitPiece == null || hitPiece.IsCut) return null;
            double snap = SnapShare * hitDistance;
            if (hitAlong <= snap && hitAlong <= hitPiece.Length - hitAlong)
                return graph.GetPatchPoint(hitPiece.StartNode);
            if (hitPiece.Length - hitAlong <= snap) return graph.GetPatchPoint(hitPiece.EndNode);
            double sine = Math.Abs(direction[0] * hitTangent[1] - direction[1] * hitTangent[0]);
            if (sine < Math.Sin(MinCutAngleDeg * Math.PI / 180)) return null;
            return new PatchPoint(hitPiece.Id, hitPiece.From + hitAlong);
        }
        private static bool DoesSegmentCross(PatchRegion region, double[] a, double[] b, int nodeA, int nodeB)
        {
            foreach (var piece in region.Pieces)
            {
                bool touches = piece.StartNode == nodeA || piece.EndNode == nodeA || piece.StartNode == nodeB ||
                               piece.EndNode == nodeB;
                double[][] points = piece.Points;
                for (int i = 1; i < points.Length; i++)
                {
                    if (touches && (i == 1 || i == points.Length - 1)) continue;
                    if (DoSegmentsIntersect(a, b, points[i - 1], points[i])) return true;
                }
            }
            return false;
        }
        #endregion  ####################################################################################################
        #region Evaluation  ############################################################################################
        private PatchEvaluation Evaluate(PatchRegion region)
        {
            PatchEvaluation evaluation;
            if (_evaluations.TryGetValue(region.Key, out evaluation)) return evaluation;
            if (IsOverBudget) return null;
            if (region.HasSlit || !(region.Area > 0)) evaluation = null;
            else if (region.Holes.Count == 0) evaluation = EvaluateDisk(region.Outer);
            else if (region.Holes.Count == 1) evaluation = EvaluateAnnulus(region.Outer, region.Holes[0], region.Area);
            else evaluation = null;
            _evaluations[region.Key] = evaluation;
            return evaluation;
        }
        /// <summary>
        /// The best lattice over the cycle: every corner an end, a side or a corner of the lattice, and every curved
        /// piece taking the quarter turns of the lattice nearest to its turn, split there into pieces of equal length;
        /// null when no lattice passes the gates. The lattice is found on the cycle listed in one way whatever piece
        /// it starts at and whichever way round the face is seen (GetCanonicalCycle), so that a region and its mirror
        /// image get the same lattice with the same trial grid.
        /// </summary>
        private static PatchEvaluation EvaluateDisk(PatchPiece[] cycle)
        {
            int m = cycle.Length;
            int start;
            bool mirrored;
            PatchPiece[] listed = GetCanonicalCycle(cycle, out start, out mirrored);
            int[] listedVertexTurns;
            PatchEvaluation evaluation = EvaluateListedDisk(listed, out listedVertexTurns);
            if (evaluation == null) return null;
            // The turns of the listed cycle on the pieces of the given one: mirrored, the listed piece j is the piece
            // start - j run back, and starts at the end of it
            int[] vertexTurns = new int[m];
            int[] edgeTurns = new int[m];
            for (int j = 0; j < m; j++)
            {
                int k = mirrored ? ((start - j) % m + m) % m : (start + j) % m;
                edgeTurns[k] = evaluation.EdgeTurns[j];
                vertexTurns[mirrored ? (k + 1) % m : k] = listedVertexTurns[j];
            }
            List<int> turns = new List<int>();
            int[] firstSides = new int[m];
            for (int k = 0; k < m; k++)
            {
                firstSides[k] = turns.Count;
                for (int p = 0; p <= Math.Abs(edgeTurns[k]); p++) turns.Add(p == 0 ? vertexTurns[k] : Math.Sign(edgeTurns[k]));
            }
            int[] directions = SubmapFaceDetector.GetDirections(turns.ToArray(), null);
            return new PatchEvaluation(false, firstSides.Select(s => directions[s]).ToArray(), edgeTurns,
                                       evaluation.MinQuality, evaluation.MeanQuality, evaluation.SizeRatio);
        }
        /// <summary>
        /// The cycle listed in a way that depends on its shape alone: from the piece, and in the direction, that give
        /// the least list of the lengths of the pieces, their kinds, their turns and the angles they start at. Listed
        /// the other way round the cycle is the mirror image of the given one, its pieces run back, so that it keeps
        /// the region on its left.
        /// </summary>
        private static PatchPiece[] GetCanonicalCycle(PatchPiece[] cycle, out int start, out bool mirrored)
        {
            int m = cycle.Length;
            double lengthStep = CanonicalLengthShare * cycle.Sum(piece => piece.Length);
            long[][] keys = new long[m][];
            long[] anglesDeg = new long[m];
            for (int k = 0; k < m; k++)
            {
                keys[k] = new long[] { lengthStep > 0 ? (long)Math.Round(cycle[k].Length / lengthStep) : 0,
                                       cycle[k].IsCut ? 1 : 0, (long)Math.Round(cycle[k].TurnDeg) };
                anglesDeg[k] = (long)Math.Round(GetAngleDeg(cycle[(k - 1 + m) % m], cycle[k]));
            }
            start = 0;
            mirrored = false;
            for (int direction = 0; direction < 2; direction++)
            {
                for (int s = 0; s < m; s++)
                {
                    if (direction == 0 && s == 0) continue;
                    int comparison = 0;
                    for (int j = 0; j < m && comparison == 0; j++)
                    {
                        int k = direction == 1 ? ((s - j) % m + m) % m : (s + j) % m;
                        int best = mirrored ? ((start - j) % m + m) % m : (start + j) % m;
                        for (int i = 0; i < 3 && comparison == 0; i++) comparison = keys[k][i].CompareTo(keys[best][i]);
                        if (comparison == 0)
                            comparison = anglesDeg[direction == 1 ? (k + 1) % m : k].CompareTo(
                                         anglesDeg[mirrored ? (best + 1) % m : best]);
                    }
                    if (comparison >= 0) continue;
                    start = s;
                    mirrored = direction == 1;
                }
            }
            PatchPiece[] listed = new PatchPiece[m];
            for (int j = 0; j < m; j++)
            {
                PatchPiece piece = cycle[mirrored ? ((start - j) % m + m) % m : (start + j) % m];
                if (mirrored)
                {
                    double[][] points = piece.Points.Reverse().Select(point => new double[] { -point[0], point[1] })
                                             .ToArray();
                    piece = new PatchPiece(piece.Kind, piece.Id, piece.GraphEdge, piece.EndNode, piece.StartNode,
                                           piece.From, piece.To, points);
                }
                listed[j] = piece;
            }
            return listed;
        }
        /// <summary>
        /// The best lattice over the cycle as it is listed, with the quarter turns it takes at the start of every
        /// piece.
        /// </summary>
        private static PatchEvaluation EvaluateListedDisk(PatchPiece[] cycle, out int[] vertexTurns)
        {
            vertexTurns = null;
            int m = cycle.Length;
            double[] anglesDeg = new double[m];
            double[] turnsDeg = new double[m];
            List<int>[] vertexOptions = new List<int>[m];
            List<double>[] vertexBounds = new List<double>[m];
            List<int>[] edgeOptions = new List<int>[m];
            for (int k = 0; k < m; k++)
            {
                if (!(cycle[k].Length > Epsilon)) return null;
                anglesDeg[k] = GetAngleDeg(cycle[(k - 1 + m) % m], cycle[k]);
                vertexOptions[k] = new List<int>();
                vertexBounds[k] = new List<double>();
                if (Math.Abs(anglesDeg[k] - 180) <= StraightToleranceDeg)
                {
                    vertexOptions[k].Add(0);
                    vertexBounds[k].Add(Math.Sin(anglesDeg[k] / 2 * Math.PI / 180));
                }
                else
                {
                    for (int turn = 1; turn >= -1; turn--)
                    {
                        double share = anglesDeg[k] / (2 - turn);
                        double bound = Math.Sin(share * Math.PI / 180);
                        if (share >= 180 || bound < MinPatchQuality || !IsCornerCount(anglesDeg[k], 2 - turn)) continue;
                        vertexOptions[k].Add(turn);
                        vertexBounds[k].Add(bound);
                    }
                    if (vertexOptions[k].Count == 0) return null;
                }
                double turnDeg = cycle[k].TurnDeg;
                turnsDeg[k] = turnDeg;
                edgeOptions[k] = new List<int>();
                if (Math.Abs(turnDeg) <= 30) edgeOptions[k].Add(0);
                else
                {
                    for (int e = -3; e <= 3; e++)
                    {
                        if (Math.Abs(turnDeg - 90 * e) <= MaxEdgeTurnDeviationDeg) edgeOptions[k].Add(e);
                    }
                    edgeOptions[k] = edgeOptions[k].OrderBy(e => Math.Abs(turnDeg - 90 * e)).ToList();
                    if (edgeOptions[k].Count == 0) return null;
                }
            }
            // Every assignment whose turns add up to four, with the least bound of its vertices
            List<int[]> vertexAssignments = new List<int[]>();
            List<int[]> edgeAssignments = new List<int[]>();
            List<double> bounds = new List<double>();
            int[] minRest = new int[m + 1];
            int[] maxRest = new int[m + 1];
            for (int k = m - 1; k >= 0; k--)
            {
                minRest[k] = minRest[k + 1] + vertexOptions[k].Min() + edgeOptions[k].Min();
                maxRest[k] = maxRest[k + 1] + vertexOptions[k].Max() + edgeOptions[k].Max();
            }
            AddAssignments(0, 0, 1, new int[m], new int[m], vertexOptions, vertexBounds, edgeOptions, minRest, maxRest,
                           vertexAssignments, edgeAssignments, bounds);
            // The assignments are tried in an order that does not depend on where the cycle starts: the best bound
            // first, then the turns that follow the angles of the corners and the turns of the pieces most closely
            double[] deviationsDeg = new double[bounds.Count];
            for (int i = 0; i < bounds.Count; i++)
            {
                for (int k = 0; k < m; k++)
                    deviationsDeg[i] += Math.Abs(anglesDeg[k] - 90 * (2 - vertexAssignments[i][k])) +
                                        Math.Abs(turnsDeg[k] - 90 * edgeAssignments[i][k]);
            }
            List<PatchEvaluation> trials = new List<PatchEvaluation>();
            List<int[]> trialVertexTurns = new List<int[]>();
            List<int> trialNumbersOfEdgeTurns = new List<int>();
            int numOfTrials = 0;
            foreach (var i in Enumerable.Range(0, bounds.Count).OrderByDescending(i => Math.Round(bounds[i], ChoiceDigits))
                                        .ThenBy(i => Math.Round(deviationsDeg[i], 3)))
            {
                if (numOfTrials >= MaxNumOfTrialGrids) break;
                List<double[][]> sides = new List<double[][]>();
                List<int> turns = new List<int>();
                int[] firstSides = new int[m];
                for (int k = 0; k < m; k++)
                {
                    int e = edgeAssignments[i][k];
                    int numOfParts = Math.Abs(e) + 1;
                    firstSides[k] = sides.Count;
                    double length = cycle[k].Length;
                    for (int p = 0; p < numOfParts; p++)
                    {
                        sides.Add(numOfParts == 1 ? cycle[k].Points :
                                  PatchPiece.GetPart(cycle[k].Points, length * p / numOfParts,
                                                     length * (p + 1) / numOfParts));
                        turns.Add(p == 0 ? vertexAssignments[i][k] : Math.Sign(e));
                    }
                }
                int[] directions = SubmapFaceDetector.GetDirections(turns.ToArray(), null);
                double[] lengths = sides.Select(PatchPiece.GetLength).ToArray();
                if (GetOppositeLengthRatio(lengths, directions) > MaxPatchLengthRatio) continue;
                numOfTrials++;
                double sizeRatio;
                double meanQuality;
                double quality = GetGridQuality(sides, directions, lengths, out sizeRatio, out meanQuality);
                if (double.IsNaN(quality) || !(sizeRatio <= MaxPatchSizeRatio)) continue;
                quality = Math.Min(quality, bounds[i]);
                if (!(quality >= MinPatchQuality) || !(meanQuality >= MinPatchMeanQuality)) continue;
                trials.Add(new PatchEvaluation(false, firstSides.Select(s => directions[s]).ToArray(),
                                               edgeAssignments[i].ToArray(), quality, meanQuality, sizeRatio));
                int numOfEdgeTurns = 0;
                for (int k = 0; k < m; k++)
                {
                    if (!cycle[k].IsCut) numOfEdgeTurns += Math.Abs(edgeAssignments[i][k]);
                }
                trialNumbersOfEdgeTurns.Add(numOfEdgeTurns);
                trialVertexTurns.Add(vertexAssignments[i]);
            }
            // Of the lattices whose worst corner is within MinQualityTolerance of the best one, the one that takes the
            // fewest quarter turns along the edges of the face, then the one with the best corners in the mean
            if (trials.Count == 0) return null;
            double minQuality = trials.Max(trial => trial.MinQuality) - MinQualityTolerance;
            int best = -1;
            for (int t = 0; t < trials.Count; t++)
            {
                if (trials[t].MinQuality < minQuality) continue;
                if (best < 0 || trialNumbersOfEdgeTurns[t] < trialNumbersOfEdgeTurns[best] ||
                    (trialNumbersOfEdgeTurns[t] == trialNumbersOfEdgeTurns[best] &&
                     Math.Round(trials[t].MeanQuality, ChoiceDigits) > Math.Round(trials[best].MeanQuality, ChoiceDigits)))
                    best = t;
            }
            vertexTurns = trialVertexTurns[best];
            return trials[best];
        }
        /// <summary>
        /// Whether a corner of the angle takes the number of elements: no more than the rule of the boundary nodes
        /// gives it, the number of quarter turns nearest to the angle and one at least, the larger of two within
        /// CornerCountTolerance of half way between them. A lattice that ran straight past a corner of 90 degrees
        /// laid two elements of 45 degrees there, and a third one where another patch had its corner at the same
        /// node of an edge.
        /// </summary>
        private static bool IsCornerCount(double angleDeg, int count)
        {
            double quarters = angleDeg / 90;
            if (Math.Abs(quarters - Math.Floor(quarters) - 0.5) < CornerCountTolerance)
                return count <= (int)Math.Ceiling(quarters);
            return count <= Math.Max(1, (int)Math.Round(quarters));
        }
        private static void AddAssignments(int k, int sum, double bound, int[] vertexTurns, int[] edgeTurns,
                                           List<int>[] vertexOptions, List<double>[] vertexBounds,
                                           List<int>[] edgeOptions, int[] minRest, int[] maxRest,
                                           List<int[]> vertexAssignments, List<int[]> edgeAssignments,
                                           List<double> bounds)
        {
            if (vertexAssignments.Count >= MaxNumOfAssignments) return;
            if (k == vertexTurns.Length)
            {
                if (sum != 4) return;
                vertexAssignments.Add((int[])vertexTurns.Clone());
                edgeAssignments.Add((int[])edgeTurns.Clone());
                bounds.Add(bound);
                return;
            }
            if (sum + minRest[k] > 4 || sum + maxRest[k] < 4) return;
            for (int v = 0; v < vertexOptions[k].Count; v++)
            {
                foreach (var e in edgeOptions[k])
                {
                    vertexTurns[k] = vertexOptions[k][v];
                    edgeTurns[k] = e;
                    AddAssignments(k + 1, sum + vertexTurns[k] + e, Math.Min(bound, vertexBounds[k][v]), vertexTurns,
                                   edgeTurns, vertexOptions, vertexBounds, edgeOptions, minRest, maxRest,
                                   vertexAssignments, edgeAssignments, bounds);
                }
            }
        }
        private static double GetOppositeLengthRatio(double[] lengths, int[] directions)
        {
            double[] sums = new double[4];
            for (int k = 0; k < lengths.Length; k++) sums[directions[k]] += lengths[k];
            double ratio = 1;
            for (int d = 0; d < 2; d++)
            {
                if (!(sums[d] > 0) || !(sums[d + 2] > 0)) return double.PositiveInfinity;
                ratio = Math.Max(ratio, Math.Max(sums[d] / sums[d + 2], sums[d + 2] / sums[d]));
            }
            return ratio;
        }
        /// <summary>
        /// The worst scaled Jacobian of the grid SubmapMapping lays with counts in proportion to the lengths of the
        /// sides, the ratio of the largest to the smallest quad
        /// by their areas and the mean scaled Jacobian of all corners; NaN when the grid is not laid or folds.
        /// </summary>
        private static double GetGridQuality(List<double[][]> sides, int[] directions, double[] lengths,
                                             out double sizeRatio, out double meanQuality)
        {
            sizeRatio = double.PositiveInfinity;
            meanQuality = 0;
            int m = sides.Count;
            int[] counts = SubmapFaceDetector.GetProportionalCounts(directions, lengths, NumOfTrialDivisions);
            if (counts == null || counts.Sum() > MaxNumOfTrialBoundaryNodes) return double.NaN;
            double[][][] edgeUv = new double[m][][];
            double[][][] edgeXyz = new double[m][][];
            for (int k = 0; k < m; k++)
            {
                edgeUv[k] = PatchPiece.Resample(sides[k], counts[k]);
                edgeXyz[k] = edgeUv[k].Select(uv => new double[] { uv[0], uv[1], 0 }).ToArray();
            }
            SubmapGrid grid;
            try
            {
                grid = SubmapMapping.Map(new int[][] { directions }, new double[][][][] { edgeUv },
                                         new double[][][][] { edgeXyz }, new int[0][], null, false, false, null,
                                         NumOfTrialSweeps);
            }
            catch (CaeException)
            {
                return double.NaN;
            }
            if (grid.NumberOfFoldedQuads > 0) return double.NaN;
            //
            int numOfBoundaryNodes = grid.NumberOfBoundaryNodes;
            double[][] points = new double[numOfBoundaryNodes + grid.NumberOfInnerNodes][];
            for (int k = 0; k < m; k++)
            {
                for (int i = 0; i < counts[k]; i++) points[grid.GetBoundaryNodeId(k, i)] = edgeUv[k][i];
            }
            for (int i = 0; i < grid.NumberOfInnerNodes; i++) points[numOfBoundaryNodes + i] = grid.InnerUv[i];
            return GetQuality(points, grid.Quads, out sizeRatio, out meanQuality);
        }
        /// <summary>
        /// The annulus between the outer cycle and the hole: both loops divided into the same number of parts of equal
        /// length, the hole turned to the place nearest to the outer loop, and joined by straight radial lines divided
        /// into as many rows as the gap holds elements of the size along the loops.
        /// </summary>
        private static PatchEvaluation EvaluateAnnulus(PatchPiece[] outerCycle, PatchPiece[] holeCycle, double area)
        {
            double[][] outer = GetClosedPolyline(outerCycle);
            double[][] hole = GetClosedPolyline(holeCycle).Reverse().ToArray();
            double outerLength = PatchPiece.GetLength(outer);
            double holeLength = PatchPiece.GetLength(hole);
            int n = NumOfAnnulusDivisions;
            double size = 0.5 * (outerLength + holeLength) / n;
            int numOfRows = Math.Max(1, (int)Math.Round(area / (0.5 * (outerLength + holeLength)) / size));
            double[][] outerPoints = PatchPiece.Resample(outer, n);
            double[][] holePoints = PatchPiece.Resample(hole, n);
            int shift = GetAnnulusShift(outerPoints, holePoints, n);
            double[][] points = new double[n * (numOfRows + 1)][];
            for (int i = 0; i < n; i++)
            {
                double[] a = holePoints[(i + shift) % n];
                double[] b = outerPoints[i];
                for (int j = 0; j <= numOfRows; j++)
                {
                    double t = (double)j / numOfRows;
                    points[j * n + i] = new double[] { a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]) };
                }
            }
            // The inner rows smoothed as the mesh of the patch is
            for (int iteration = 0; iteration < NumOfAnnulusSmoothings; iteration++)
            {
                for (int j = 1; j < numOfRows; j++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        double[] left = points[j * n + (i + n - 1) % n];
                        double[] right = points[j * n + (i + 1) % n];
                        double[] below = points[(j - 1) * n + i];
                        double[] above = points[(j + 1) * n + i];
                        points[j * n + i] = new double[] { 0.25 * (left[0] + right[0] + below[0] + above[0]),
                                                           0.25 * (left[1] + right[1] + below[1] + above[1]) };
                    }
                }
            }
            int[][] quads = new int[n * numOfRows][];
            for (int j = 0; j < numOfRows; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    int i1 = (i + 1) % n;
                    quads[j * n + i] = new int[] { j * n + i, j * n + i1, (j + 1) * n + i1, (j + 1) * n + i };
                }
            }
            double sizeRatio;
            double meanQuality;
            double quality = GetQuality(points, quads, out sizeRatio, out meanQuality);
            if (double.IsNaN(quality) || !(quality >= MinPatchQuality) || !(meanQuality >= MinPatchMeanQuality) ||
                !(sizeRatio <= MaxAnnulusSizeRatio)) return null;
            return new PatchEvaluation(true, null, null, quality, meanQuality, sizeRatio);
        }
        /// <summary>
        /// The shift of the points of the hole that brings them nearest to the points of the outer loop in the sum of
        /// the squared distances.
        /// </summary>
        public static int GetAnnulusShift(double[][] outerPoints, double[][] holePoints, int n)
        {
            int bestShift = 0;
            double bestSum = double.MaxValue;
            for (int shift = 0; shift < n; shift++)
            {
                double sum = 0;
                for (int i = 0; i < n && sum < bestSum; i++)
                {
                    double distance = PatchPiece.GetDistance(outerPoints[i], holePoints[(i + shift) % n]);
                    sum += distance * distance;
                }
                if (sum < bestSum)
                {
                    bestSum = sum;
                    bestShift = shift;
                }
            }
            return bestShift;
        }
        public static double[][] GetClosedPolyline(PatchPiece[] cycle)
        {
            List<double[]> points = new List<double[]>();
            foreach (var piece in cycle)
            {
                for (int i = points.Count == 0 ? 0 : 1; i < piece.Points.Length; i++) points.Add(piece.Points[i]);
            }
            return points.ToArray();
        }
        /// <summary>
        /// The worst scaled Jacobian of the quads, the ratio of the largest to the smallest
        /// quad by their areas and the mean scaled Jacobian of all corners; NaN when a quad folds.
        /// </summary>
        private static double GetQuality(double[][] points, int[][] quads, out double sizeRatio,
                                         out double meanQuality)
        {
            sizeRatio = double.PositiveInfinity;
            meanQuality = 0;
            double minArea = double.MaxValue;
            double maxArea = 0;
            double signedArea = 0;
            foreach (var quad in quads)
            {
                double area = ThreeBlockMapping.GetSignedArea(quad.Select(id => points[id]).ToArray(), 4);
                signedArea += area;
                minArea = Math.Min(minArea, Math.Abs(area));
                maxArea = Math.Max(maxArea, Math.Abs(area));
            }
            if (minArea > 0) sizeRatio = maxArea / minArea;
            double orientation = signedArea < 0 ? -1 : 1;
            double minQuality = 1;
            foreach (var quad in quads)
            {
                for (int c = 0; c < 4; c++)
                {
                    double quality = QuadSmoothing.GetScaledJacobian(points, quad, c, orientation);
                    if (!(quality > 0)) return double.NaN;
                    meanQuality += quality / (4 * quads.Length);
                    minQuality = Math.Min(minQuality, quality);
                }
            }
            return minQuality;
        }
        #endregion  ####################################################################################################
        #region Geometry  ##############################################################################################
        /// <summary>
        /// The interior angle between two pieces that follow each other with the region on their left.
        /// </summary>
        public static double GetAngleDeg(PatchPiece previous, PatchPiece next)
        {
            double[] incoming = previous.EndTangent;
            double[] outgoing = next.StartTangent;
            double turn = Math.Atan2(incoming[0] * outgoing[1] - incoming[1] * outgoing[0],
                                     incoming[0] * outgoing[0] + incoming[1] * outgoing[1]);
            return 180 - turn * 180 / Math.PI;
        }
        private static double GetCounterclockwiseAngleDeg(double[] from, double[] to)
        {
            double angle = Math.Atan2(from[0] * to[1] - from[1] * to[0], from[0] * to[0] + from[1] * to[1]) * 180 /
                           Math.PI;
            return angle < 0 ? angle + 360 : angle;
        }
        private static double GetAngleBetweenDeg(double[] a, double[] b)
        {
            return Math.Abs(Math.Atan2(a[0] * b[1] - a[1] * b[0], a[0] * b[0] + a[1] * b[1])) * 180 / Math.PI;
        }
        /// <summary>
        /// The distance along the polyline where it has turned the given share of its whole turn.
        /// </summary>
        private static double GetAlongAtTurn(double[][] points, double fraction)
        {
            double total = PatchPiece.GetTurnDeg(points);
            double target = fraction * total;
            double turned = 0;
            double along = 0;
            for (int i = 1; i < points.Length - 1; i++)
            {
                along += PatchPiece.GetDistance(points[i - 1], points[i]);
                if (!(PatchPiece.GetDistance(points[i - 1], points[i]) > 0) ||
                    !(PatchPiece.GetDistance(points[i], points[i + 1]) > 0)) continue;
                double[] a = PatchPiece.GetDirection(points[i - 1], points[i]);
                double[] b = PatchPiece.GetDirection(points[i], points[i + 1]);
                turned += Math.Atan2(a[0] * b[1] - a[1] * b[0], a[0] * b[0] + a[1] * b[1]) * 180 / Math.PI;
                if (Math.Abs(turned) >= Math.Abs(target)) return along;
            }
            return 0.5 * PatchPiece.GetLength(points);
        }
        private static double[] GetTangentAt(double[][] points, double along)
        {
            double travelled = 0;
            for (int i = 1; i < points.Length; i++)
            {
                double segment = PatchPiece.GetDistance(points[i - 1], points[i]);
                if (travelled + segment >= along && segment > 0)
                {
                    if (along - travelled < 1E-9 * segment && i > 1)
                        return PatchPiece.GetDirection(points[i - 2], points[i]);
                    if (travelled + segment - along < 1E-9 * segment && i < points.Length - 1)
                        return PatchPiece.GetDirection(points[i - 1], points[i + 1]);
                    return PatchPiece.GetDirection(points[i - 1], points[i]);
                }
                travelled += segment;
            }
            return PatchPiece.GetDirection(points[points.Length - 2], points[points.Length - 1]);
        }
        private static double[] GetCentroid(PatchPiece[] cycle)
        {
            double[][] points = GetClosedPolyline(cycle);
            double x = 0;
            double y = 0;
            for (int i = 0; i < points.Length - 1; i++)
            {
                x += points[i][0];
                y += points[i][1];
            }
            return new double[] { x / (points.Length - 1), y / (points.Length - 1) };
        }
        private static void GetClosestPoints(PatchPiece[] first, PatchPiece[] second, out double[] a, out double[] b)
        {
            double[][] pointsA = GetClosedPolyline(first);
            double[][] pointsB = GetClosedPolyline(second);
            a = pointsA[0];
            b = pointsB[0];
            double best = double.MaxValue;
            foreach (var pointA in pointsA)
            {
                foreach (var pointB in pointsB)
                {
                    double distance = PatchPiece.GetDistance(pointA, pointB);
                    if (distance < best)
                    {
                        best = distance;
                        a = pointA;
                        b = pointB;
                    }
                }
            }
        }
        /// <summary>
        /// The distance s along the ray and the share t along the segment where the ray meets the segment.
        /// </summary>
        private static bool IntersectRay(double[] start, double[] direction, double[] a, double[] b, out double s,
                                         out double t)
        {
            s = 0;
            t = 0;
            double ex = b[0] - a[0];
            double ey = b[1] - a[1];
            double denominator = direction[0] * ey - direction[1] * ex;
            double length = Math.Sqrt(ex * ex + ey * ey);
            if (Math.Abs(denominator) < Epsilon * length) return false;
            double wx = a[0] - start[0];
            double wy = a[1] - start[1];
            s = (wx * ey - wy * ex) / denominator;
            t = (wx * direction[1] - wy * direction[0]) / denominator;
            return t >= -1E-9 && t <= 1 + 1E-9;
        }
        private static bool DoSegmentsIntersect(double[] a, double[] b, double[] c, double[] d)
        {
            double d1 = Cross(c, d, a);
            double d2 = Cross(c, d, b);
            double d3 = Cross(a, b, c);
            double d4 = Cross(a, b, d);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }
        private static double Cross(double[] o, double[] a, double[] b)
        {
            return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]);
        }
        #endregion  ####################################################################################################
    }
}
