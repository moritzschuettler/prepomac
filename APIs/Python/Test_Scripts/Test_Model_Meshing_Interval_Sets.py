#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks IntervalProblem on its own, without a mesher, where it splits its edges into the sets no row ties together and
#solves each set apart. Any integer may be an edge id: the patch mesher numbers the variables of its cuts and of the
#parts of its edges from -1 down, as a source of Solid_part-11 of as1-tu-203.stp split into 9 patches does, whose
#70 and more variables were solved in two sets with -1 left out of the set of its rows.
#
#  - A chain of 70 edges whose first edge is split into the parts -1 and -2, and a cut -3 as long as the part -1: the
#    rows -1 + -2 = 1 and -1 = -3 tie -1 to the chain, which fills a set of its own, and every hard row is kept.
#  - The same edges added the other way round, the variables first: the same counts.
#  - A row that names no edge at all is kept or not whatever the counts are, and the other rows are still solved.
#  - The same problem solved five times: the same counts every time.
#
#  PrePoMax.com -u MM_TON_S_C --script Test_Model_Meshing_Interval_Sets.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.
import clr
clr.AddReference('CaeMesh')
from CaeMesh import IntervalProblem, IntervalRowTierEnum
from System import Array, Func

CHAIN = 70
TARGETS = {-1: 3, -2: 2, -3: 3}
TIMEOUT_SECONDS = 5


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def ids(values):
    return Array[int](values)


def make_problem(variables_first, empty_row=False):
    problem = IntervalProblem(Func[int, int](lambda edge_id: TARGETS.get(edge_id, 5)))
    edge_ids = list(range(1, CHAIN + 1))
    for edge_id in (sorted(TARGETS) + edge_ids) if variables_first else (edge_ids + sorted(TARGETS)):
        problem.AddEdge(edge_id)
    for edge_id in edge_ids[:-1]:
        problem.AddEqualSums("Chain %d" % edge_id, IntervalRowTierEnum.Hard, ids([edge_id]), ids([edge_id + 1]))
    if empty_row:
        problem.AddEqualSums("Empty", IntervalRowTierEnum.Hard, ids([]), ids([]))
    problem.AddEqualSums("Split", IntervalRowTierEnum.Hard, ids([-1, -2]), ids([1]))
    problem.AddEqualSums("Cut", IntervalRowTierEnum.Hard, ids([-1]), ids([-3]))
    return problem


def solve(problem, name):
    solution = problem.Solve(False, TIMEOUT_SECONDS)
    check(solution.HasCounts, "%s: no counts (%s)" % (name, solution.StatusName))
    check(len(solution.ViolatedRows) == 0, "%s: %d rows violated" % (name, len(solution.ViolatedRows)))
    counts = dict((int(edge_id), int(solution.EdgeIdNumOfElements[edge_id]))
                  for edge_id in solution.EdgeIdNumOfElements)
    check(len(counts) == CHAIN + len(TARGETS), "%s: %d counts" % (name, len(counts)))
    check(counts[-1] + counts[-2] == counts[1] and counts[-1] == counts[-3],
          "%s: 1, -1, -2, -3 carry %d, %d, %d, %d" % (name, counts[1], counts[-1], counts[-2], counts[-3]))
    check(len(set(counts[e] for e in range(1, CHAIN + 1))) == 1, "%s: the chain is not even" % name)
    return counts


def main():
    first = solve(make_problem(False), "edges first")
    print("edges first: chain %d, -1 %d, -2 %d, -3 %d" % (first[1], first[-1], first[-2], first[-3]))
    other = solve(make_problem(True), "variables first")
    check(other == first, "variables first: other counts")
    solve(make_problem(False, True), "empty row")
    for run in range(5):
        check(solve(make_problem(False), "run %d" % run) == first, "run %d: other counts" % run)
    print("TEST PASSED")


main()
