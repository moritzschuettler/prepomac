#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that the journal writes a model item whose region is a reference point or a part named as the application
#names the regions it makes from a selection (Internal_Selection...): a windowless session opened on the model
#records the items over its MCP endpoint, and this session, which starts from an empty model as the journal does,
#runs the journal and must end up with the same regions.
#
#The journal knows a node set, an element set or a surface made from a selection by its name alone and writes the
#selection instead; an item that names one without a selection has no API form. A reference point and a part are
#never made from a selection, whatever they are called, so the items that name them are written as they are. A
#node set, an element set and a surface are refused such a name, which Test_Model_Region_Reserved_Names.py checks.
#
#  PrePoMax.com --script Test_Journal_Region_Names.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.request

# A console program started from a process without a visible console opens a window of its own
NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)

MODELS = os.path.join(os.path.dirname(os.path.abspath(sys.argv[0])), "Models")
MODEL = "cube.inp"
SESSIONS = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~/Library/Application Support")), "PrePoMax", "sessions")
# The settings file Run_Tests.py was given with --settings: the automation server of a child session serves only with
# the access token of its settings, so the children read the same file
TEST_SETTINGS = ["--settings", os.environ["PPM_TEST_SETTINGS"]] if os.environ.get("PPM_TEST_SETTINGS") else []
PROTOCOL_VERSION = "2024-11-05"
CHILD_TIMEOUT = 600
PREFIX = "PyTest_Journal_"
POINT = "Internal_Selection-9_" + PREFIX + "Point"
PART = "Internal_Selection-9_" + PREFIX + "Part"
MATERIAL = PREFIX + "Steel"
SECTION = PREFIX + "Solid"
STEP = PREFIX + "Static"
FIXED = PREFIX + "Fixed"
GRAVITY = PREFIX + "Gravity"
RECORDED = """
pmx.model.reference_points.add('%(point)s', [0, 0, 2])
pmx.model.parts.rename(pmx.model.parts.first().name, '%(part)s')
pmx.model.materials.add('%(material)s', pmx.create.elastic(210000, 0.3))
pmx.model.sections.add_solid('%(section)s', '%(material)s', pmx.create.region('PartName', '%(part)s'))
step = pmx.model.steps.add_static('%(step)s')
step.bcs.add_fixed('%(fixed)s', pmx.create.region('ReferencePointName', '%(point)s'))
step.loads.add_gravity('%(gravity)s', pmx.create.region('PartName', '%(part)s'), f3=-1)
""" % {"point": POINT, "part": PART, "material": MATERIAL, "section": SECTION, "step": STEP, "fixed": FIXED,
       "gravity": GRAVITY}
EXPECTED = str([["ReferencePointName", POINT], ["PartName", PART], ["PartName", PART]])
READ = ("str([[item.region_type, item.region_name] for item in (pmx.model.steps[%r].bcs[%r], "
        "pmx.model.steps[%r].loads[%r], pmx.model.sections[%r])])" % (STEP, FIXED, STEP, GRAVITY, SECTION))


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def free_port(first=8840):
    for port in range(first, first + 40):
        probe = socket.socket()
        try:
            probe.bind(("127.0.0.1", port))
            return port
        except OSError:
            continue
        finally:
            probe.close()
    raise Exception("TEST FAILED: no free port to test with")


class Endpoint(object):
    """The MCP endpoint of the recording session."""

    def __init__(self, url, token):
        self.url = url
        self.token = token
        self._id = 0
        self.call("initialize", {"protocolVersion": PROTOCOL_VERSION, "capabilities": {},
                                 "clientInfo": {"name": "Test_Journal_Region_Names", "version": "1.0"}})
        self.notify("notifications/initialized")

    def _post(self, message, timeout):
        request = urllib.request.Request(self.url, data=json.dumps(message).encode("utf-8"), method="POST")
        request.add_header("Content-Type", "application/json")
        request.add_header("Authorization", "Bearer " + self.token)
        with urllib.request.urlopen(request, timeout=timeout) as answer:
            return answer.status, answer.read().decode("utf-8")

    def call(self, method, parameters=None, timeout=300):
        self._id += 1
        message = {"jsonrpc": "2.0", "id": self._id, "method": method}
        if parameters is not None:
            message["params"] = parameters
        status, text = self._post(message, timeout)
        check(status == 200, method + " answered HTTP " + str(status) + ": " + text)
        answer = json.loads(text)
        check("error" not in answer, method + " failed: " + str(answer.get("error")))
        return answer["result"]

    def notify(self, method):
        status, text = self._post({"jsonrpc": "2.0", "method": method}, 60)
        check(status == 202, method + " answered HTTP " + str(status) + ": " + text)

    def json_tool(self, name, arguments=None):
        result = self.call("tools/call", {"name": name, "arguments": arguments or {}})
        text = result["content"][0]["text"]
        check(not result.get("isError"), name + " reported an error: " + text)
        return json.loads(text)


class ChildSession(object):
    """A PrePoMax session with no window of its own, opened on the model."""

    def __init__(self):
        self.directory = tempfile.mkdtemp(prefix="journal_region_names_")
        self.log = open(os.path.join(self.directory, "child.log"), "w")
        arguments = [sys.executable, "--rpc", "On", "--rpcPort", str(free_port()), "-g", "No",
                     "--noSettingsSave", *TEST_SETTINGS, "--timeout", str(CHILD_TIMEOUT), "-w", self.directory,
                     "-f", os.path.join(MODELS, MODEL), "-u", "MM_TON_S_C"]
        self.process = subprocess.Popen(arguments, stdout=self.log, stderr=subprocess.STDOUT, creationflags=NO_WINDOW)

    def endpoint(self, timeout=120.0):
        path = os.path.join(SESSIONS, str(self.process.pid) + ".json")
        deadline = time.time() + timeout
        while time.time() < deadline:
            check(self.process.poll() is None, "the recording session exited early")
            if os.path.exists(path):
                try:
                    info = json.load(open(path))
                    if info.get("url"):
                        return Endpoint(info["url"], info["token"])
                except (ValueError, IOError):
                    pass
            time.sleep(0.2)
        raise Exception("TEST FAILED: no session file appeared at " + path)

    def close(self):
        if self.process.poll() is None:
            self.process.kill()
            self.process.wait()
        self.log.close()
        shutil.rmtree(self.directory, ignore_errors=True)


def wait_until_idle(endpoint, timeout=120.0):
    deadline = time.time() + timeout
    while time.time() < deadline:
        if endpoint.json_tool("get_status")["isIdle"]:
            return
        time.sleep(0.2)
    raise Exception("TEST FAILED: the recording session stayed busy")


def record():
    """The journal of the items, and their regions, as the recording session holds them."""
    session = ChildSession()
    try:
        endpoint = session.endpoint()
        wait_until_idle(endpoint)
        result = endpoint.json_tool("run_python", {"source": RECORDED})
        check(not result.get("failed"), "the items could not be recorded: " + str(result))
        history = endpoint.json_tool("get_history", {"include_journal": True})
        journal = history["journal"]
        check(journal["refusedCommandCount"] == 0, "nothing may be refused: " + str(journal["refusals"]))
        answer = endpoint.json_tool("eval_expression", {"expression": READ})
        check(not answer["failed"], "the recorded regions could not be read: " + str(answer.get("error")))
        return journal["source"], answer["value"]
    finally:
        session.close()


def main():
    check(os.path.exists(os.path.join(MODELS, MODEL)), "the " + MODEL + " fixture is missing from " + MODELS)
    source, recorded = record()
    check(recorded == EXPECTED, "the regions were recorded as " + recorded + ", expected " + EXPECTED)
    for name in (SECTION, FIXED, GRAVITY):
        check(name in source, name + " is missing from the journal:" + os.linesep + source)
    try:
        exec(source, {"pmx": pmx})
    except Exception as ex:
        raise Exception("TEST FAILED: the journal did not replay: " + str(ex) + os.linesep + source)
    replayed = eval(READ, {"pmx": pmx})
    check(replayed == EXPECTED, "the regions replayed as " + replayed + ", recorded as " + EXPECTED)
    pmx.model.steps.remove([STEP])
    pmx.model.sections.remove([SECTION])
    pmx.model.materials.remove([MATERIAL])
    pmx.model.reference_points.remove([POINT])
    print("TEST PASSED")


main()
