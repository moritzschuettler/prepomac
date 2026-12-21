#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the surfaces of an imported .inp file: an element surface given by element ids, by element sets that
#share a face type and by both, its export and import again, and that a surface the import cannot read is
#reported. The model is the one the script runs on.
#
#  PrePoMax.com -f inp_surfaces.inp -u MM_TON_S_C --script Test_Model_Region_Import.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import json
import os
import shutil
import subprocess
import tempfile

# A console program started from a process without a visible console opens a window of its own
NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)

MODEL_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Models", "inp_surfaces.inp")
SURFACES_MARKER = "PYTEST_SURFACES "
# What a session prints about its surfaces: the validity, the face ids and the area by the surface name
SURFACES_SCRIPT = ("import json\n"
                   "print('" + SURFACES_MARKER + "' + json.dumps({s.name: [bool(s.valid), sorted(s.get_face_ids()), "
                   "round(s.area, 9)] for s in pmx.model.surfaces}))\n")
# The faces S1, S2 and S3 of the two unit cubes, as ten times the element id plus the face
EXPECTED_SURFACES = {"BY_IDS": [True, [11, 21], 2.0],
                     "TWO_SETS": [True, [11, 21], 2.0],
                     "MIXED": [True, [10, 20, 22], 3.0],
                     "ONE_SET": [True, [11], 1.0]}


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def get_surfaces():
    return {s.name: [bool(s.valid), sorted(s.get_face_ids()), round(s.area, 9)] for s in pmx.model.surfaces}


def run_session(model_file):
    """Opens the model file in a session of its own and returns its surfaces and what its console showed."""
    import System
    executable = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName
    launcher = os.path.join(os.path.dirname(executable), "PrePoMax.com")
    check(os.path.isfile(launcher), launcher + " does not exist")
    work_directory = tempfile.mkdtemp(prefix="PyTest_Region_Import_")
    try:
        script = os.path.join(work_directory, "surfaces.py")
        with open(script, "w") as writer:
            writer.write(SURFACES_SCRIPT)
        completed = subprocess.run([launcher, "-f", model_file, "-u", "MM_TON_S_C", "--script", script, "-g", "No",
                                    "-x", "Yes", "-w", work_directory, "--timeout", "120"],
                                   stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=300,
                                   creationflags=NO_WINDOW)
        output = completed.stdout.decode("utf-8", "replace")
        check(completed.returncode == 0, "the session on " + os.path.basename(model_file) + " must exit with 0, not " +
              str(completed.returncode) + ": " + output[-3000:])
        lines = [line for line in output.splitlines() if line.startswith(SURFACES_MARKER)]
        check(len(lines) == 1, "the session must print its surfaces once: " + output[-3000:])
        return json.loads(lines[0][len(SURFACES_MARKER):]), output
    finally:
        shutil.rmtree(work_directory, ignore_errors=True)


def test_imported_surfaces():
    surfaces = get_surfaces()
    check(surfaces == EXPECTED_SURFACES, "the surfaces must import with the faces the file gives them: " + str(surfaces))
    # The element sets that share a face type are collected for the surface and stay what they were
    for name, element_ids in [("EA", [1]), ("EB", [2])]:
        check(list(pmx.model.element_sets[name].get_element_ids()) == element_ids,
              "the element set " + name + " must keep its elements")


def test_export_and_import_again():
    work_directory = tempfile.mkdtemp(prefix="PyTest_Region_Export_")
    try:
        file_name = os.path.join(work_directory, "exported.inp")
        pmx.export_to_calculix(file_name)
        with open(file_name, "r") as reader:
            exported = reader.read()
        # A surface is written by element sets, also the one that was read by element ids
        block = exported.split("*Surface, Name=BY_IDS, Type=Element\n", 1)[1].split("*", 1)[0]
        rows = [[value.strip() for value in line.split(",")] for line in block.splitlines() if line.strip()]
        check(len(rows) == 1 and rows[0][1] == "S2" and "*Elset, Elset=" + rows[0][0] + "\n" in exported,
              "the surface read by element ids must be exported by an element set of its own: " + block)
        surfaces, output = run_session(file_name)
        check(surfaces == EXPECTED_SURFACES, "the exported surfaces must import again as they were: " + str(surfaces))
        check("Error" not in output, "the exported file must import without an error: " + output[-3000:])
    finally:
        shutil.rmtree(work_directory, ignore_errors=True)


def test_failed_surfaces_are_reported():
    # The import of the file a session is started on reports what it could not read, as File - Import does. A
    # surface that lost a face is kept and invalid, so it cannot pass for the surface of the file
    with open(MODEL_FILE, "r") as reader:
        mesh = reader.read().split("*SURFACE", 1)[0]
    work_directory = tempfile.mkdtemp(prefix="PyTest_Region_Failed_")
    try:
        file_name = os.path.join(work_directory, "failed.inp")
        with open(file_name, "w") as writer:
            writer.write(mesh +
                         "*SURFACE, NAME=NO_FACE, TYPE=ELEMENT\nEA, SPOS\n"
                         "*SURFACE, NAME=NO_SET, TYPE=ELEMENT\nEA, S2\nNOSET, S2\n"
                         "*SURFACE, NAME=NO_ELEMENT, TYPE=ELEMENT\n1, S2\n99, S2\n"
                         "*SURFACE, NAME=GOOD, TYPE=ELEMENT\n2, S2\n")
        surfaces, output = run_session(file_name)
    finally:
        shutil.rmtree(work_directory, ignore_errors=True)
    expected = {"NO_SET": [False, [11], 1.0], "NO_ELEMENT": [False, [11], 1.0], "GOOD": [True, [21], 1.0]}
    check(surfaces == expected, "a surface that cannot be read must not be imported, and one that lost a face must "
          "be invalid: " + str(surfaces))
    for error in ["Error: The face type 'SPOS' of the surface 'NO_FACE' is not supported: *SURFACE, NAME=NO_FACE",
                  "Error: The element set 'NOSET' of the surface 'NO_SET' was not found.",
                  "Error: The element 99 of the surface 'NO_ELEMENT' was not found.",
                  "There were errors while importing the file/files."]:
        check(error in output, "the import must report '" + error + "': " + output[-3000:])


def main():
    check(pmx.model.is_open(), "a model must be open")
    test_imported_surfaces()
    test_export_and_import_again()
    test_failed_surfaces_are_reported()
    print("TEST PASSED")


main()
