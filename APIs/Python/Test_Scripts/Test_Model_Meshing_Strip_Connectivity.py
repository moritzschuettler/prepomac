#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the connectivity of the transition strip (CaeMesh.PatchStripPlan.Build) on the counts of its sides alone, without
#geometry: a strip with a collar along a start side of three segments and forward transitions (10 + 12 + 10 elements,
#24 after the collar, to an end side of 18, six rows), one with a collar and reverse transitions (the crown of
#component8: 6 + 13 + 14 + 6 elements, 27 after the collar, to 33, four rows) and one without a collar (39 to 33, four
#rows). For each, the quads close the loop - every edge of the boundary in one quad, every other edge in two of opposite
#turns, the Euler characteristic of a disc - and the valences are those of the plan: one element at the four corners of
#the strip and at the corners inside the start side, two at every other boundary node, and the nodes of three and of
#five elements of the joins and the transitions only, none of them a node of a quad on the boundary.
#
#  PrePoMax.com --script Test_Model_Meshing_Strip_Connectivity.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import clr
clr.AddReference('CaeMesh')
from CaeMesh import PatchStripPlan
from System import Array, Int32

# name: the segments of the four sides in loop order, the first side of the rows, and the valences of the inner nodes
CASES = [("collar forward", [[10, 12, 10], [6], [18], [6]], 1, [3] * 6 + [5] * 8),
         ("collar reverse", [[6, 13, 14, 6], [4], [33], [4]], 1, [3] * 6 + [5] * 9),
         ("no collar", [[39], [4], [33], [4]], 1, [3] * 6 + [5] * 6)]


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def run(name, segments, row_side, expected_valences):
    counts = Array[Array[Int32]]([Array[Int32](side) for side in segments])
    plan, reason = PatchStripPlan.Create(counts, row_side, None)
    check(plan is not None, name + ": no plan - " + str(reason))
    # the boundary nodes numbered along the loop, every side from its first corner to the next
    sides = []
    node = 0
    total = sum(sum(side) for side in segments)
    for side in segments:
        n = sum(side)
        sides.append([(node + i) % total for i in range(n + 1)])
        node += n
    first = plan.StartSide
    start = sides[first]
    end_side = sides[(first + 1) % 4]
    end = sides[(first + 2) % 4][::-1]
    start_side = sides[(first + 3) % 4][::-1]
    corners = [0]
    for count in segments[first][:-1]: corners.append(corners[-1] + count)
    corners.append(len(start) - 1)
    quads, new_nodes = plan.Build(Array[Int32](start), Array[Int32](end), Array[Int32](start_side),
                                  Array[Int32](end_side), Array[Int32](corners), total, None)
    quads = [list(q) for q in quads]
    num_of_nodes = total + new_nodes.Count
    check(all(len(set(q)) == 4 for q in quads), name + ": a quad repeats a node")
    uses = {}
    for q in quads:
        for k in range(4):
            uses.setdefault(tuple(sorted((q[k], q[(k + 1) % 4]))), []).append((q[k], q[(k + 1) % 4]))
    loop_edges = set(tuple(sorted((i, (i + 1) % total))) for i in range(total))
    boundary = [edge for edge, used in uses.items() if len(used) == 1]
    check(set(boundary) == loop_edges, name + ": the edges used once are not the loop")
    check(all(len(used) in (1, 2) for used in uses.values()), name + ": an edge is in more than two quads")
    check(all(used[0] == (used[1][1], used[1][0]) for used in uses.values() if len(used) == 2),
          name + ": two quads turn against each other")
    check(num_of_nodes - len(uses) + len(quads) == 1, name + ": the quads are no disc")
    valence = [0] * num_of_nodes
    for q in quads:
        for v in q: valence[v] += 1
    one = set([start[0], start[-1], end[0], end[-1]] + [start[c] for c in corners[1:-1]])
    wrong = [v for v in range(total) if valence[v] != (1 if v in one else 2)]
    check(not wrong, name + ": boundary nodes of the wrong valence " + str([(v, valence[v]) for v in wrong]))
    irregular = [v for v in range(total, num_of_nodes) if valence[v] != 4]
    on_boundary = set(v for q in quads if any(n < total for n in q) for v in q)
    check(sorted(valence[v] for v in irregular) == expected_valences,
          name + ": inner valences " + str(sorted(valence[v] for v in irregular)))
    check(not any(v in on_boundary for v in irregular), name + ": an irregular node is in a quad on the boundary")
    print("%s: %d quads, %d inner nodes, irregular %s, transitions at %s %s" %
          (name, len(quads), num_of_nodes - total, sorted(valence[v] for v in irregular), list(plan.TransitionStarts),
           "in reverse" if plan.IsReversed else "forward"))


for case in CASES:
    run(*case)
print("TEST PASSED")
