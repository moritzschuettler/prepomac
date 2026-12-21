#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that the journal of a composite shell section replays after the material of one of its layers was removed:
#a windowless session opened on the model records the section, the removal of the material and two replaces of the
#section over its MCP endpoint, and this session, which starts from an empty model as the journal does, runs the
#journal and must end up with the same section.
#
#The layers of a composite shell section are written whole, so the journal of a replace names the removed material
#in its layer, and the API keeps it because a layer of the section holds that name. The first replace gives only an
#offset, the second gives the layers in another order with the removed material among them.
#
#  PrePoMax.com --script Test_Journal_Composite_Sections.py -g No -x Yes -w <dir>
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
MODEL = "composite_shells.inp"
SESSIONS = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~/Library/Application Support")), "PrePoMax", "sessions")
# The settings file Run_Tests.py was given with --settings: the automation server of a child session serves only with
# the access token of its settings, so the children read the same file
TEST_SETTINGS = ["--settings", os.environ["PPM_TEST_SETTINGS"]] if os.environ.get("PPM_TEST_SETTINGS") else []
PROTOCOL_VERSION = "2024-11-05"
CHILD_TIMEOUT = 600
PREFIX = "PyTest_Journal_"
PLY = PREFIX + "Ply"
REMOVED_PLY = PREFIX + "Removed_Ply"
OFFSET_ONLY = PREFIX + "Offset_Only"
LAYERS_GIVEN = PREFIX + "Layers_Given"
RECORDED = """
materials = pmx.model.materials
sections = pmx.model.sections
materials.add('%(ply)s', pmx.create.elastic_lamina([[140000, 10000, 0.3, 5000, 5000, 3500, 0]]))
materials.add('%(removed_ply)s', pmx.create.elastic_lamina([[40000, 10000, 0.3, 4000, 4000, 3500, 0]]))
sections.add_composite_shell('%(offset_only)s', pmx.create.region('ElementSetName', 'PLATE'),
                             [[0.5, '%(ply)s', 0], [0.5, '%(removed_ply)s', 90]])
sections.add_composite_shell('%(layers_given)s', pmx.create.region('ElementSetName', 'INCLINED'),
                             [[0.5, '%(ply)s', 0], [0.5, '%(removed_ply)s', 90]])
materials.remove(['%(removed_ply)s'])
sections.replace_composite_shell('%(offset_only)s', offset=0.25)
sections.replace_composite_shell('%(layers_given)s', layers=[[0.75, '%(removed_ply)s', 45], [0.5, '%(ply)s', 0]],
                                 symmetric=True)
""" % {"ply": PLY, "removed_ply": REMOVED_PLY, "offset_only": OFFSET_ONLY, "layers_given": LAYERS_GIVEN}
EXPECTED = {OFFSET_ONLY: str([0.25, False, [[0.5, PLY, 0.0], [0.5, REMOVED_PLY, 90.0]], False]),
            LAYERS_GIVEN: str([0.0, True, [[0.75, REMOVED_PLY, 45.0], [0.5, PLY, 0.0]], False])}
READ = "(lambda s: str([s.offset, s.symmetric, [list(row) for row in s.layers], s.valid]))(pmx.model.sections[%r])"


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
                                 "clientInfo": {"name": "Test_Journal_Composite_Sections", "version": "1.0"}})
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
        self.directory = tempfile.mkdtemp(prefix="journal_composite_sections_")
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


def recorded_values(endpoint):
    values = {}
    for name in EXPECTED:
        answer = endpoint.json_tool("eval_expression", {"expression": READ % name})
        check(not answer["failed"], "the recorded " + name + " could not be read: " + str(answer.get("error")))
        values[name] = answer["value"]
    return values


def record():
    """The journal of the sections, and their values, as the recording session holds them."""
    session = ChildSession()
    try:
        endpoint = session.endpoint()
        wait_until_idle(endpoint)
        result = endpoint.json_tool("run_python", {"source": RECORDED})
        check(not result.get("failed"), "the sections could not be recorded: " + str(result))
        history = endpoint.json_tool("get_history", {"include_journal": True})
        journal = history["journal"]
        check(journal["refusedCommandCount"] == 0, "nothing may be refused: " + str(journal["refusals"]))
        return journal["source"], recorded_values(endpoint)
    finally:
        session.close()


def main():
    check(os.path.exists(os.path.join(MODELS, MODEL)), "the " + MODEL + " fixture is missing from " + MODELS)
    source, recorded = record()
    for name, expected in EXPECTED.items():
        check(recorded[name] == expected, name + " was recorded as " + recorded[name] + ", expected " + expected)
    check(source.count("replace_composite_shell") == 2, "the journal must carry both replaces:" + os.linesep + source)
    try:
        exec(source, {"pmx": pmx})
    except Exception as ex:
        raise Exception("TEST FAILED: the journal did not replay: " + str(ex) + os.linesep + source)
    for name, expected in EXPECTED.items():
        replayed = eval(READ % name, {"pmx": pmx})
        check(replayed == expected, name + " replayed as " + replayed + ", recorded as " + expected)
    pmx.model.sections.remove(list(EXPECTED))
    pmx.model.materials.remove([PLY])
    print("TEST PASSED")


main()
