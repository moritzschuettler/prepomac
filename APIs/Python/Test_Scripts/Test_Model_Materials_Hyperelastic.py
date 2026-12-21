#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the hyperelastic material property: every model reads back under the pmx.create arguments, the
#refusals of a wrong row, order and value, the exclusion of another elastic and of a plastic property, the
#solver input of one and two line models, temperature dependent rows and the import
#of *Hyperelastic from an input file. Then it stretches the unit cube by uniaxial tension with a Neo-Hooke, an
#Ogden and a polynomial material, nearly incompressible, and compares the axial Cauchy stress CalculiX gives
#with the closed form one of an incompressible material. Last, it replaces the cube by a flat plate of S4, S4R, S8R,
#S3 and S6 shells, which CalculiX expands to solids, stretches it in its plane the same way and checks the same
#stress, no stress across and the lateral contraction of an incompressible membrane. The test curves the material
#dialog plots, get_test_stresses and get_stability_limits, are compared with closed forms of an incompressible
#material written here for every model, at a compressibility too small to matter, with the initial Young's modulus
#of a compressible one, and with the cube in the uniaxial, equibiaxial and pure shear test solved by CalculiX for a
#compressible material and for zero compressibilities, which the solver replaces.
#
#  PrePoMax.com -f cube.inp -u MM_TON_S_C --script Test_Model_Materials_Hyperelastic.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
import shutil
import tempfile

PREFIX = "PyTest_Hyper_"


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def check_raises(function, message, fragment=None):
    try:
        function()
    except Exception as ex:
        kind, text = type(ex).__name__, str(ex)
        if kind != "PythonAPIException" or "   at " in text:
            raise Exception("TEST FAILED: " + message + " - the refusal must be a PythonAPIException without a " +
                            ".NET stack trace, not " + kind + ": " + text[0:500])
        if fragment is not None and fragment not in text:
            raise Exception("TEST FAILED: " + message + " - the refusal must mention '" + fragment + "': " + text)
        return
    raise Exception("TEST FAILED: " + message)


def clean():
    for collection in [pmx.jobs, pmx.model.steps, pmx.model.sections, pmx.model.materials, pmx.model.node_sets]:
        names = [n for n in collection.get_names() if n.startswith(PREFIX)]
        if names:
            collection.remove(names)


def plain(value):
    if value is None or isinstance(value, (str, int, float)):
        return value
    return [plain(v) for v in value]


def close(first, second, tolerance=1e-9):
    first, second = plain(first), plain(second)
    if isinstance(first, list) and isinstance(second, list):
        return len(first) == len(second) and all(close(a, b, tolerance) for a, b in zip(first, second))
    if isinstance(first, (int, float)) and isinstance(second, (int, float)):
        return abs(first - second) <= tolerance * max(1.0, abs(first), abs(second))
    return first == second


def exported_deck():
    export_file = os.path.join(tempfile.gettempdir(), "pytest_hyperelastic_materials.inp")
    if os.path.isfile(export_file):
        os.remove(export_file)
    pmx.export_to_calculix(export_file)
    with open(export_file, "r") as reader:
        exported = reader.read()
    os.remove(export_file)
    return exported


def material_block(deck, material_name):
    block = deck.split("*Material, Name=" + material_name + "\n", 1)[1]
    return block.split("*Material", 1)[0].split("*Solid section", 1)[0].split("*Step", 1)[0]


def data_lines(block, keyword):
    lines = block.split(keyword, 1)[1].strip().split("\n")[1:]
    result = []
    for line in lines:
        if line.startswith("*"):
            break
        result.append([float(v) for v in line.split(",")])
    return result


MODELS = [
    ("NeoHooke", None, [[0.5, 0.01, 0]]),
    ("MooneyRivlin", None, [[0.4, 0.1, 0.01, 0]]),
    ("Yeoh", None, [[0.5, -0.01, 0.001, 0.01, 0.0, 0.0, 0]]),
    ("ArrudaBoyce", None, [[1.0, 7.0, 0.01, 0]]),
    ("Ogden", 1, [[1.0, 2.0, 0.01, 0]]),
    ("Ogden", 2, [[0.6, 1.3, 0.01, 5.0, 0.01, 0.0, 0]]),
    ("Ogden", 3, [[0.6, 1.3, 0.001, 5.0, -0.01, -2.0, 0.01, 0.0, 0.0, 0]]),
    ("Polynomial", 1, [[0.4, 0.1, 0.01, 0]]),
    ("Polynomial", 2, [[0.4, 0.1, 0.01, 0.002, 0.001, 0.01, 0.0, 0]]),
    ("Polynomial", 3, [[0.4, 0.1, 0.01, 0.002, 0.001, 1e-4, 2e-4, 3e-4, 4e-4, 0.01, 0.0, 0.0, 0]]),
    ("ReducedPolynomial", 1, [[0.5, 0.01, 0]]),
    ("ReducedPolynomial", 2, [[0.5, 0.01, 0.01, 0.0, 0]]),
    ("ReducedPolynomial", 3, [[0.5, -0.01, 0.001, 0.01, 0.0, 0.0, 0]]),
]


def make(model, order, rows):
    if order is None:
        return pmx.create.hyperelastic(model, rows)
    return pmx.create.hyperelastic(model, rows, order=order)


def test_makers():
    for model, order, rows in MODELS:
        prop = make(model, order, rows)
        check(prop.property_type == "hyperelastic", "unexpected property type " + prop.property_type)
        values = prop.get_values()
        check(values["model"] == model, "the model did not read back: " + str(values))
        check(values["order"] == (order or 1), "the order did not read back: " + str(values))
        check(close(values["coefficients"], rows), "the coefficients did not read back for " + model + ": " +
              str(plain(values["coefficients"])))
        again = pmx.create.hyperelastic(**values).get_values()
        check(close(again["coefficients"], rows) and again["model"] == model,
              "the values did not go back into pmx.create.hyperelastic for " + model)
    # The model name is matched without regard to case, as every other enumeration argument is
    check(pmx.create.hyperelastic("neohooke", [[0.5, 0, 0]]).get_values()["model"] == "NeoHooke",
          "the model name must be matched without regard to case")
    # An expression stays an expression
    prop = pmx.create.hyperelastic("MooneyRivlin", [["=0.2*2", 0.1, 0, 0]])
    check(prop.get_values()["coefficients"][0][0] == "=0.2*2", "an expression did not read back as typed")


def test_refusals():
    check_raises(lambda: pmx.create.hyperelastic("NeoHooke", [[0.5, 0.01]]), "a row without a temperature")
    check_raises(lambda: pmx.create.hyperelastic("NeoHooke", [[0.5, 0.1, 0.01, 0]]), "a row too long")
    check_raises(lambda: pmx.create.hyperelastic("NeoHooke", 0.5), "a single value instead of rows")
    check_raises(lambda: pmx.create.hyperelastic("VanDerWaals", [[1, 2, 0]]), "an unknown model", "NeoHooke")
    check_raises(lambda: pmx.create.hyperelastic("NeoHooke", [[0.5, 0, 0]], order=2), "an order for Neo-Hooke",
                 "order")
    check_raises(lambda: pmx.create.hyperelastic("Ogden", [[1, 2, 0, 0]], order=4), "an order of 4", "order")
    check_raises(lambda: pmx.create.hyperelastic("NeoHooke", [[0.5, -0.01, 0]]), "a negative compressibility")
    check_raises(lambda: pmx.create.hyperelastic("NeoHooke", [[0, 0.01, 0]]), "a zero shear modulus",
                 "shear modulus")
    check_raises(lambda: pmx.create.hyperelastic("MooneyRivlin", [[0.1, -0.2, 0, 0]]),
                 "a negative initial shear modulus", "shear modulus")
    check_raises(lambda: pmx.create.hyperelastic("ArrudaBoyce", [[1, 1, 0, 0]]), "a locking stretch of 1",
                 "The hyperelastic material must have a locking stretch")
    check_raises(lambda: pmx.create.hyperelastic("ArrudaBoyce", [[1, 2, 0, 20], [1, 1, 0, 50]]),
                 "a locking stretch of 1 in the second row", "Hyperelastic data point 2 must have a locking stretch")
    check_raises(lambda: pmx.create.hyperelastic("Ogden", [[1, 0, 0, 0]]), "a zero Ogden exponent")
    check_raises(lambda: pmx.create.hyperelastic("NeoHooke", [[0.5, 0, 50], [0.4, 0, 20]]),
                 "decreasing temperatures", "increasing")
    materials = pmx.model.materials
    neo_hooke = pmx.create.hyperelastic("NeoHooke", [[0.5, 0.01, 0]])
    check_raises(lambda: materials.add(PREFIX + "Two", [neo_hooke, pmx.create.elastic(10, 0.3)]),
                 "a hyperelastic and an elastic property in one material", "elastic")
    check_raises(lambda: materials.add(PREFIX + "Plastic", [neo_hooke, pmx.create.plastic([[1, 0, 0]])]),
                 "a hyperelastic and a plastic property in one material", "plastic")
    check_raises(lambda: materials.add(PREFIX + "Rows", pmx.create.hyperelastic("NeoHooke",
                                                                              [[0.5, 0, 0], [0.4, 0, 100]])),
                 "two rows in a material that is not temperature dependent", "temperature_dependent")
    check(not materials.contains(PREFIX + "Two") and not materials.contains(PREFIX + "Plastic"),
          "a refused material was added")


def test_solver_input():
    materials = pmx.model.materials
    materials.add(PREFIX + "Neo", pmx.create.hyperelastic("NeoHooke", [[0.5, 0.01, 0]]))
    materials.add(PREFIX + "Ogden3", pmx.create.hyperelastic("Ogden", MODELS[6][2], order=3))
    materials.add(PREFIX + "Poly3", pmx.create.hyperelastic("Polynomial", MODELS[9][2], order=3))
    materials.add(PREFIX + "Arruda", [pmx.create.hyperelastic("ArrudaBoyce", [[1.0, 7.0, 0.01, 0]]),
                                     pmx.create.density(1.1e-9)])
    materials.add(PREFIX + "Temp", pmx.create.hyperelastic("MooneyRivlin", [[0.4, 0.1, 0.01, 20],
                                                                             [0.3, 0.08, 0.02, 80]]),
                  temperature_dependent=True)
    check(list(materials[PREFIX + "Arruda"].get_property_types()) == ["hyperelastic", "density"],
          "unexpected property types " + str(list(materials[PREFIX + "Arruda"].get_property_types())))
    deck = exported_deck()
    neo = material_block(deck, PREFIX + "Neo")
    check("*Hyperelastic, Neo Hooke\n" in neo, "Neo-Hooke was not exported:\n" + neo)
    check(close(data_lines(neo, "*Hyperelastic"), [[0.5, 0.01]]), "unexpected Neo-Hooke data:\n" + neo)
    ogden = material_block(deck, PREFIX + "Ogden3")
    check("*Hyperelastic, Ogden, N=3\n" in ogden, "Ogden N=3 was not exported:\n" + ogden)
    check(close(data_lines(ogden, "*Hyperelastic"), [MODELS[6][2][0][0:8], [MODELS[6][2][0][8]]]),
          "Ogden N=3 must be written on two lines of 8 and 1 values:\n" + ogden)
    poly = material_block(deck, PREFIX + "Poly3")
    check("*Hyperelastic, Polynomial, N=3\n" in poly, "Polynomial N=3 was not exported:\n" + poly)
    check(close(data_lines(poly, "*Hyperelastic"), [MODELS[9][2][0][0:8], MODELS[9][2][0][8:12]]),
          "Polynomial N=3 must be written on two lines of 8 and 4 values:\n" + poly)
    arruda = material_block(deck, PREFIX + "Arruda")
    check("*Hyperelastic, Arruda-Boyce\n" in arruda and "*Density" in arruda,
          "Arruda-Boyce with density was not exported:\n" + arruda)
    check("*Elastic" not in neo + ogden + poly + arruda, "a hyperelastic material must not get *Elastic")
    temp = material_block(deck, PREFIX + "Temp")
    check("*Hyperelastic, Mooney-Rivlin\n" in temp, "Mooney-Rivlin was not exported:\n" + temp)
    check(close(data_lines(temp, "*Hyperelastic"), [[0.4, 0.1, 0.01, 20], [0.3, 0.08, 0.02, 80]]),
          "both temperature rows must be written with their temperatures:\n" + temp)
    for name in ["Neo", "Ogden3", "Poly3", "Arruda", "Temp"]:
        materials.remove([PREFIX + name])


def test_import():
    work = tempfile.mkdtemp(prefix="pytest_hyper_import_")
    file_name = os.path.join(work, "materials.inp")
    with open(file_name, "w") as writer:
        writer.write("*Material, Name=" + PREFIX + "Imported_Ogden\n"
                     "*Hyperelastic, Ogden, N=3\n"
                     "0.6, 1.3, 0.001, 5.0, -0.01, -2.0, 0.01, 0.0\n"
                     "0.0\n"
                     "*Material, Name=" + PREFIX + "Imported_Default\n"
                     "*Hyperelastic\n"
                     "0.4, 0.1, 0.01\n"
                     "*Material, Name=" + PREFIX + "Imported_Temp\n"
                     "*Hyperelastic, Neo Hooke\n"
                     "0.5, 0.01, 20\n"
                     "0.4, 0.01, 80\n")
    try:
        pmx.import_file(file_name, only_materials=True)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    materials = pmx.model.materials
    for name in ["Imported_Ogden", "Imported_Default", "Imported_Temp"]:
        check(materials.contains(PREFIX + name), "the material " + name + " was not imported")
    ogden = list(materials[PREFIX + "Imported_Ogden"].get_properties())[0].get_values()
    check(ogden["model"] == "Ogden" and ogden["order"] == 3, "the Ogden model did not import: " + str(ogden))
    check(close(ogden["coefficients"], [[0.6, 1.3, 0.001, 5.0, -0.01, -2.0, 0.01, 0.0, 0.0, 0]]),
          "the Ogden coefficients did not import: " + str(plain(ogden["coefficients"])))
    default = list(materials[PREFIX + "Imported_Default"].get_properties())[0].get_values()
    check(default["model"] == "Polynomial" and default["order"] == 1,
          "a *Hyperelastic without a model must be the first order polynomial: " + str(default))
    temp_material = materials[PREFIX + "Imported_Temp"]
    check(temp_material.temperature_dependent, "temperatures on the data lines must make the material temperature "
                                               "dependent")
    temp = list(temp_material.get_properties())[0].get_values()
    check(close(temp["coefficients"], [[0.5, 0.01, 20], [0.4, 0.01, 80]]),
          "the temperature rows did not import: " + str(plain(temp["coefficients"])))
    materials.remove([PREFIX + "Imported_Ogden", PREFIX + "Imported_Default", PREFIX + "Imported_Temp"])


def stretch_invariants(stretch):
    return stretch * stretch + 2 / stretch, 2 * stretch + 1 / (stretch * stretch)


def neo_hooke_stress(c10, stretch):
    return 2 * c10 * (stretch * stretch - 1 / stretch)


def ogden_stress(terms, stretch):
    return sum(2 * mu / alpha * (stretch ** alpha - stretch ** (-alpha / 2)) for mu, alpha in terms)


def polynomial_stress(c, stretch):
    c10, c01, c20, c11, c02, c30, c21, c12, c03 = c
    i1, i2 = stretch_invariants(stretch)
    a, b = i1 - 3, i2 - 3
    dw_di1 = c10 + 2 * c20 * a + c11 * b + 3 * c30 * a * a + 2 * c21 * a * b + c12 * b * b
    dw_di2 = c01 + c11 * a + 2 * c02 * b + c21 * a * a + 2 * c12 * a * b + 3 * c03 * b * b
    return 2 * (stretch * stretch - 1 / stretch) * (dw_di1 + dw_di2 / stretch)


def solve_uniaxial(name, prop, stretch, work):
    return solve_cube(name, prop, "Uniaxial", stretch, work)


def solve_cube(name, prop, test, stretch, work):
    # The unit cube is a single element whose bottom nodes are 1 to 4 and top nodes 5 to 8, and nodes 2, 3, 6 and 7
    # lie on the face x = 1. The top is moved axially, so the stretch is homogeneous. In the uniaxial test the cube
    # is free to contract laterally, in the equibiaxial one the face x = 1 is moved by the same stretch and in the
    # pure shear one no node moves in y. The lateral displacement returned is that of node 7 in the free direction
    part_selection = pmx.create.selection_by_ids('femodel', 'elements', 'parts', [pmx.model.parts.first().id])
    pmx.model.materials.add(PREFIX + name, prop)
    pmx.model.sections.add_solid(PREFIX + name, PREFIX + name, part_selection)
    step = pmx.model.steps.add_static(PREFIX + name, incrementation_type="Automatic",
                                      initial_time_increment=0.1, max_time_increment=0.25)
    nodes = lambda ids: pmx.create.selection_by_ids('femodel', 'nodes', 'nodes', ids)
    step.bcs.add_displacement_rotation(PREFIX + name + "_Bottom", nodes([1, 2, 3, 4]), u3=0)
    if test == "Uniaxial":
        step.bcs.add_displacement_rotation(PREFIX + name + "_Origin", nodes([1]), u1=0, u2=0)
        step.bcs.add_displacement_rotation(PREFIX + name + "_X_Axis", nodes([2]), u2=0)
        step.bcs.add_displacement_rotation(PREFIX + name + "_Y_Axis", nodes([4]), u1=0)
    elif test == "Equibiaxial":
        step.bcs.add_displacement_rotation(PREFIX + name + "_X_Back", nodes([1, 4, 5, 8]), u1=0)
        step.bcs.add_displacement_rotation(PREFIX + name + "_X_Front", nodes([2, 3, 6, 7]), u1=stretch - 1)
        step.bcs.add_displacement_rotation(PREFIX + name + "_Origin", nodes([1]), u2=0)
    elif test == "PureShear":
        step.bcs.add_displacement_rotation(PREFIX + name + "_X_Back", nodes([1, 4, 5, 8]), u1=0)
        step.bcs.add_displacement_rotation(PREFIX + name + "_Y_Held", nodes(list(range(1, 9))), u2=0)
    step.bcs.add_displacement_rotation(PREFIX + name + "_Top", nodes([5, 6, 7, 8]), u3=stretch - 1)
    pmx.jobs.add(PREFIX + name, work_directory=work)
    status = pmx.jobs[PREFIX + name].run(timeout=300)
    check(status == "OK", "the " + name + " analysis did not succeed, got " + status + "\n" +
          pmx.jobs[PREFIX + name].get_output()[-3000:])
    pmx.jobs.open_results(PREFIX + name)
    result = pmx.results.current
    step_id = list(result.steps.get_ids())[-1]
    increment_id = list(result.steps[step_id].increments.get_ids())[-1]
    top = result.get_nodal_value(step_id, increment_id, 'DISP', 'U3', 7)
    stress = result.get_nodal_value(step_id, increment_id, 'STRESS', 'S33', 7)
    lateral = result.get_nodal_value(step_id, increment_id, 'DISP', 'U2' if test == "Equibiaxial" else 'U1', 7)
    pmx.model.steps.remove([PREFIX + name])
    pmx.model.sections.remove([PREFIX + name])
    pmx.model.materials.remove([PREFIX + name])
    pmx.jobs.remove([PREFIX + name])
    check(close(top, stretch - 1, 1e-6), name + ": the top did not move by " + str(stretch - 1) + ": " + str(top))
    return stress, lateral


def test_uniaxial(work):
    stretch = 1.5
    # A compressibility a thousandth of the shear compliance keeps the volume change below a percent of the
    # stretch, so the stress of the incompressible closed form is met to a percent
    cases = [
        ("Neo", pmx.create.hyperelastic("NeoHooke", [[0.5, 0.002, 0]]), neo_hooke_stress(0.5, stretch)),
        ("Ogden", pmx.create.hyperelastic("Ogden", [[0.6, 1.3, 0.001, 5.0, -0.01, -2.0, 0.002, 0, 0, 0]], order=3),
         ogden_stress([(0.6, 1.3), (0.001, 5.0), (-0.01, -2.0)], stretch)),
        ("Poly", pmx.create.hyperelastic("Polynomial", [[0.4, 0.1, 0.01, 0.002, 0.001, 1e-4, 2e-4, 3e-4, 4e-4,
                                                         0.002, 0, 0, 0]], order=3),
         polynomial_stress([0.4, 0.1, 0.01, 0.002, 0.001, 1e-4, 2e-4, 3e-4, 4e-4], stretch)),
    ]
    for name, prop, expected in cases:
        stress, lateral = solve_uniaxial(name, prop, stretch, work)
        check(abs(stress - expected) <= 0.01 * abs(expected),
              name + ": the axial Cauchy stress " + str(stress) + " differs from the closed form " + str(expected))
        expected_lateral = 1 / math.sqrt(stretch) - 1
        check(abs(lateral - expected_lateral) <= 0.01 * abs(expected_lateral),
              name + ": the lateral displacement " + str(lateral) + " is not nearly incompressible " +
              str(expected_lateral))
        print(name + ": S33 = %.5f, closed form %.5f" % (stress, expected))


ARRUDA_BOYCE_FACTORS = [1 / 2, 1 / 20, 11 / 1050, 19 / 7000, 519 / 673750]


def test_invariants(test, stretch):
    if test == "Uniaxial":
        return stretch ** 2 + 2 / stretch, 2 * stretch + stretch ** -2
    if test == "Equibiaxial":
        return 2 * stretch ** 2 + stretch ** -4, stretch ** 4 + 2 * stretch ** -2
    return stretch ** 2 + 1 + stretch ** -2, stretch ** 2 + 1 + stretch ** -2


def closed_form_true_stress(model, order, row, test, stretch):
    """The Cauchy stress of the loaded direction of an incompressible test, from the strain energy of the model."""
    # The stretch of the stress free direction and the one of the third direction the I2 term is weighted by
    free, third = {"Uniaxial": (stretch ** -0.5, stretch ** -0.5), "Equibiaxial": (stretch ** -2, stretch),
                   "PureShear": (1 / stretch, 1.0)}[test]
    if model == "Ogden":
        return sum(2 * row[2 * i] / row[2 * i + 1] * (stretch ** row[2 * i + 1] - free ** row[2 * i + 1])
                   for i in range(order))
    i1, i2 = test_invariants(test, stretch)
    if model == "ArrudaBoyce":
        mu, locking = row[0], row[1]
        dw_di1 = sum(mu * (i + 1) * f * i1 ** i / locking ** (2 * i) for i, f in enumerate(ARRUDA_BOYCE_FACTORS))
        dw_di2 = 0
    else:
        names = {"NeoHooke": ["10"], "MooneyRivlin": ["10", "01"], "Yeoh": ["10", "20", "30"],
                 "Polynomial": ["10", "01", "20", "11", "02", "30", "21", "12", "03"][:[2, 5, 9][order - 1]],
                 "ReducedPolynomial": ["10", "20", "30"][:order]}[model]
        a, b = i1 - 3, i2 - 3
        dw_di1 = dw_di2 = 0
        for name, c in zip(names, row):
            i, j = int(name[0]), int(name[1])
            if i > 0:
                dw_di1 += i * c * a ** (i - 1) * b ** j
            if j > 0:
                dw_di2 += j * c * a ** i * b ** (j - 1)
    return 2 * (stretch ** 2 - free ** 2) * (dw_di1 + third ** 2 * dw_di2)


# A compressibility of 1e-11 keeps the volume change of the curves below 1e-8 up to the largest stresses, so they
# meet the closed forms of an incompressible material to 1e-6
TINY_D = 1e-11
CURVE_CASES = [
    ("NeoHooke", 1, [0.5, TINY_D]),
    ("MooneyRivlin", 1, [0.4, 0.1, TINY_D]),
    ("Yeoh", 1, [0.5, -0.02, 0.003, TINY_D, 0, 0]),
    ("ArrudaBoyce", 1, [0.9, 2.5, TINY_D]),
    ("Ogden", 2, [0.6, 1.3, 0.01, 5.0, TINY_D, 0]),
    ("Ogden", 3, [0.6, 1.3, 0.001, 5.0, -0.01, -2.0, TINY_D, 0, 0]),
    ("Polynomial", 2, [0.4, 0.1, 0.01, 0.002, 0.001, TINY_D, 0]),
    ("Polynomial", 3, [0.4, 0.1, 0.01, 0.002, 0.001, 1e-4, 2e-4, 3e-4, 4e-4, TINY_D, 0, 0]),
    ("ReducedPolynomial", 3, [0.5, 0.01, 0.001, TINY_D, 0, 0]),
]


CUBE_TESTS = ["Uniaxial", "Equibiaxial", "PureShear"]
CUBE_TOLERANCE = 1e-3


def make_curve(model, order, rows):
    return make(model, order if model in ("Ogden", "Polynomial", "ReducedPolynomial") else None, rows)


def find_stability_limit(model, order, row, test, end):
    # The stretch nearest to 1 at which the slope of the nominal stress turns negative, by bisection of the slope
    slope = lambda s: (closed_form_true_stress(model, order, row, test, s * (1 + 1e-7)) / (s * (1 + 1e-7)) -
                       closed_form_true_stress(model, order, row, test, s * (1 - 1e-7)) / (s * (1 - 1e-7))) / (2e-7 * s)
    count = 20000
    previous = 1.0
    for k in range(1, count + 1):
        stretch = math.exp(math.log(end) * k / count)
        if slope(stretch) <= 0:
            low, high = previous, stretch
            for _ in range(60):
                middle = (low + high) / 2
                if slope(middle) > 0:
                    low = middle
                else:
                    high = middle
            return (low + high) / 2
        previous = stretch
    return None


def test_curves(work):
    stretches = [0.4, 0.7, 0.95, 1.0, 1.3, 2.0, 3.5]
    for model, order, row in CURVE_CASES:
        prop = make_curve(model, order, [row + [0]])
        for test in ["Uniaxial", "Equibiaxial", "PureShear"]:
            nominal = plain(prop.get_test_stresses(test, stretches))
            true = plain(prop.get_test_stresses(test.lower(), stretches, true_stress=True))
            for stretch, nominal_stress, true_stress in zip(stretches, nominal, true):
                expected = closed_form_true_stress(model, order, row, test, stretch)
                check(close(true_stress, expected, 1e-6),
                      model + " " + str(order) + " " + test + " at " + str(stretch) + ": the true stress " +
                      str(true_stress) + " differs from the closed form " + str(expected))
                check(close(nominal_stress * stretch, true_stress, 1e-6),
                      model + " " + test + ": the nominal stress is not the true stress over the stretch")
    # The initial slope of the uniaxial nominal stress is the Young's modulus 9 K G / (3 K + G) of the initial shear
    # modulus G = 2 C10 and bulk modulus K = 2 / D1, where the solver replaces a D1 of 0 with 0.1 / G
    for d1, modulus in [(0.5, 9 * 4 * 1 / (3 * 4 + 1)), (0, 9 * 20 * 1 / (3 * 20 + 1))]:
        prop = make_curve("NeoHooke", 1, [[0.5, d1, 0]])
        low, high = plain(prop.get_test_stresses("Uniaxial", [1 - 1e-6, 1 + 1e-6]))
        check(close((high - low) / 2e-6, modulus, 1e-6),
              "the initial uniaxial slope of Neo-Hooke with D1 = " + str(d1) + " must be " + str(modulus) + ", got " +
              str((high - low) / 2e-6))
    neo_hooke = make_curve("NeoHooke", 1, [[0.5, TINY_D, 0]])
    # A temperature dependent property gives the stresses of the row asked for
    rows = make_curve("NeoHooke", 1, [[0.5, TINY_D, 20], [0.3, TINY_D, 80]])
    check(close(plain(rows.get_test_stresses("PureShear", [2.0], row=1))[0],
                closed_form_true_stress("NeoHooke", 1, [0.3], "PureShear", 2.0) / 2.0, 1e-6),
          "the second row must give the stresses of its own coefficients")
    check_raises(lambda: rows.get_test_stresses("PureShear", [2.0], row=2), "a row past the last one", "row")
    check_raises(lambda: neo_hooke.get_test_stresses("Shear", [2.0]), "an unknown test", "Uniaxial")
    check_raises(lambda: neo_hooke.get_test_stresses("Uniaxial", [0.0]), "a zero stretch", "stretches")
    check_raises(lambda: pmx.create.elastic(10, 0.3).get_test_stresses("Uniaxial", [1.5]),
                 "the test stresses of an elastic property", "hyperelastic")
    check_raises(lambda: neo_hooke.get_stability_limits("Uniaxial", min_stretch=1.2), "a minimum stretch above 1",
                 "min_stretch")
    # A Neo-Hooke material is stable in every test. A negative C10 of Mooney-Rivlin and a negative C20 of Yeoh make
    # the stress fall in some tests, from the stretches the slope of the closed form turns negative at, which the
    # property finds to 1e-6
    for test in ["Uniaxial", "Equibiaxial", "PureShear"]:
        check(plain(neo_hooke.get_stability_limits(test)) == [None, None],
              "Neo-Hooke must be stable in the " + test + " test")
    unstable = [("MooneyRivlin", 1, [-0.1, 0.4, TINY_D]), ("Yeoh", 1, [0.5, -0.05, 0.001, TINY_D, 0, 0])]
    for model, order, row in unstable:
        prop = make_curve(model, order, [row + [0]])
        for test in ["Uniaxial", "Equibiaxial", "PureShear"]:
            limits = plain(prop.get_stability_limits(test, min_stretch=0.1, max_stretch=10))
            for limit, end in zip(limits, [0.1, 10]):
                expected = find_stability_limit(model, order, row, test, end)
                if expected is None:
                    check(limit is None, model + " " + test + ": no limit expected toward " + str(end) + ", got " +
                          str(limit))
                else:
                    check(limit is not None and abs(math.log(limit / expected)) <= 1e-6,
                          model + " " + test + ": the stability limit " + str(limit) + " differs from " +
                          str(expected))
                print(model + " " + test + " toward " + str(end) + ": limit %s, closed form %s" % (limit, expected))
    # CalculiX gives the stress of the curves for the cube in every test, with a compressibility that lets the volume
    # grow by tens of percent, a second volumetric term of Yeoh, and with zero compressibilities, which the solver
    # replaces: a D1 by 0.1 over the initial shear modulus and a D2 or D3 by its square or cube
    stretch = 1.5
    solved = [("Neo", "NeoHooke", 1, [0.5, 1.0], CUBE_TESTS),
              ("Arruda", "ArrudaBoyce", 1, [0.9, 2.5, 1.0], CUBE_TESTS),
              ("Ogden", "Ogden", 3, [0.6, 1.3, 0.001, 5.0, -0.01, -2.0, 1.0, 0, 0], CUBE_TESTS),
              ("Yeoh", "Yeoh", 1, [0.5, -0.02, 0.003, 1.0, 0.2, 0], CUBE_TESTS),
              ("NeoZero", "NeoHooke", 1, [0.5, 0], ["Uniaxial"]),
              ("ArrudaZero", "ArrudaBoyce", 1, [0.9, 2.5, 0], ["Uniaxial"]),
              ("OgdenZero", "Ogden", 3, [0.6, 1.3, 0.001, 5.0, -0.01, -2.0, 0, 0, 0], ["Uniaxial"])]
    for name, model, order, row, tests in solved:
        prop = make_curve(model, order, [row + [0]])
        for test in tests:
            expected = plain(prop.get_test_stresses(test, [stretch], true_stress=True))[0]
            stress, lateral = solve_cube(name + test, prop, test, stretch, work)
            check(abs(stress - expected) <= CUBE_TOLERANCE * abs(expected),
                  name + " " + test + ": the axial Cauchy stress " + str(stress) + " differs from the curve " +
                  str(expected))
            print(name + " " + test + ": S33 = %.5f, curve %.5f" % (stress, expected))


PLATE_SIZE = 10.0
PLATE_DIVISIONS = 2


def plate_node_id(i, j):
    # The nodes sit on a grid of 2n + 1 by 2n + 1 points, so the quadratic elements find their midside and center
    # nodes on it; a linear element uses the even points only
    return j * (2 * PLATE_DIVISIONS + 1) + i + 1


def write_shell_plate(file_name, element_type):
    """A flat square shell plate in the xy plane; returns the ids of its nodes, keyed by their grid indices."""
    connectivity = []
    for j in range(0, 2 * PLATE_DIVISIONS, 2):
        for i in range(0, 2 * PLATE_DIVISIONS, 2):
            c1, c2, c3, c4 = (i, j), (i + 2, j), (i + 2, j + 2), (i, j + 2)
            m12, m23, m34, m41, mc = (i + 1, j), (i + 2, j + 1), (i + 1, j + 2), (i, j + 1), (i + 1, j + 1)
            if element_type in ("S4", "S4R"):
                connectivity.append([c1, c2, c3, c4])
            elif element_type in ("S8", "S8R"):
                connectivity.append([c1, c2, c3, c4, m12, m23, m34, m41])
            elif element_type == "S3":
                connectivity += [[c1, c2, c3], [c1, c3, c4]]
            elif element_type == "S6":
                connectivity += [[c1, c2, c3, m12, m23, mc], [c1, c3, c4, mc, m34, m41]]
    # The import numbers the nodes from 1 without gaps, so the file does too
    used = sorted(set(point for element in connectivity for point in element), key=lambda p: plate_node_id(*p))
    node_ids = {point: node_id for node_id, point in enumerate(used, 1)}
    step = PLATE_SIZE / (2 * PLATE_DIVISIONS)
    lines = ["*NODE"]
    for i, j in used:
        lines.append("%d, %.6f, %.6f, 0" % (node_ids[(i, j)], step * i, step * j))
    lines.append("*ELEMENT, TYPE=%s, ELSET=%sPlate" % (element_type, PREFIX))
    for element_id, element in enumerate(connectivity, 1):
        lines.append("%d, %s" % (element_id, ", ".join(str(node_ids[p]) for p in element)))
    with open(file_name, "w") as writer:
        writer.write("\n".join(lines) + "\n")
    return node_ids


def solve_shell_uniaxial(name, element_type, prop, stretch, work):
    # The plate is held in its plane, its left edge axially and one corner laterally, and its right edge is moved,
    # so the membrane stretch is homogeneous and the plate is free to contract across and through its thickness
    pmx.model.parts.remove([part.name for part in pmx.model.parts])
    pmx.model.element_sets.remove(list(pmx.model.element_sets.get_names()))
    mesh_file_name = os.path.join(work, PREFIX + element_type + ".inp")
    nodes = write_shell_plate(mesh_file_name, element_type)
    pmx.import_file(mesh_file_name)
    part = pmx.model.parts.first()
    check(part.part_type == "Shell", "the plate must be a shell part, it is " + part.part_type)
    last = 2 * PLATE_DIVISIONS
    left = [node_id for (i, j), node_id in nodes.items() if i == 0]
    right = [node_id for (i, j), node_id in nodes.items() if i == last]
    by_ids = lambda ids: pmx.create.selection_by_ids('femodel', 'nodes', 'nodes', ids)
    pmx.model.materials.add(PREFIX + name, prop)
    pmx.model.sections.add_shell(PREFIX + name, PREFIX + name,
                                 pmx.create.selection_by_ids('femodel', 'elements', 'parts', [part.id]),
                                 thickness=0.5)
    step = pmx.model.steps.add_static(PREFIX + name, incrementation_type="Automatic",
                                      initial_time_increment=0.1, max_time_increment=0.25)
    step.bcs.add_displacement_rotation(PREFIX + name + "_Plane", by_ids(list(nodes.values())), u3=0)
    step.bcs.add_displacement_rotation(PREFIX + name + "_Left", by_ids(left), u1=0)
    step.bcs.add_displacement_rotation(PREFIX + name + "_Origin", by_ids([nodes[(0, 0)]]), u2=0)
    step.bcs.add_displacement_rotation(PREFIX + name + "_Right", by_ids(right), u1=(stretch - 1) * PLATE_SIZE)
    pmx.jobs.add(PREFIX + name, work_directory=work)
    status = pmx.jobs[PREFIX + name].run(timeout=300)
    check(status == "OK", "the " + name + " shell analysis did not succeed, got " + status + "\n" +
          pmx.jobs[PREFIX + name].get_output()[-3000:])
    pmx.jobs.open_results(PREFIX + name)
    result = pmx.results.current
    step_id = list(result.steps.get_ids())[-1]
    increment_id = list(result.steps[step_id].increments.get_ids())[-1]
    # The result numbers the nodes of a shell apart from the model, so the homogeneous fields are read by their
    # extremes: the stress is the same on every node, and the largest motions are those of the far edges
    fields = result.steps[step_id].increments[increment_id].fields
    extremes = lambda field, component: fields[field].components[component].get_extremes()
    axial = extremes('DISP', 'U1').max_value
    lateral = extremes('DISP', 'U2').min_value
    s11, s22 = extremes('STRESS', 'S11'), extremes('STRESS', 'S22')
    stress = (s11.min_value + s11.max_value) / 2
    across = max(abs(s22.min_value), abs(s22.max_value))
    check(s11.max_value - s11.min_value <= 0.01 * abs(stress),
          name + ": the axial stress must be homogeneous, it is " + str(s11.min_value) + " to " + str(s11.max_value))
    pmx.model.steps.remove([PREFIX + name])
    pmx.model.sections.remove([PREFIX + name])
    pmx.model.materials.remove([PREFIX + name])
    pmx.jobs.remove([PREFIX + name])
    check(close(axial, (stretch - 1) * PLATE_SIZE, 1e-6), name + ": the right edge did not move: " + str(axial))
    return stress, across, lateral / PLATE_SIZE


def test_shells(work):
    # The cube is replaced, so this runs last. A thin plate in uniaxial tension carries the same stress as a bar,
    # so the closed form of the solid test holds for every shell element type
    stretch = 1.5
    neo_hooke = pmx.create.hyperelastic("NeoHooke", [[0.5, 0.002, 0]])
    ogden = pmx.create.hyperelastic("Ogden", [[0.6, 1.3, 0.001, 5.0, -0.01, -2.0, 0.002, 0, 0, 0]], order=3)
    cases = [("Neo_" + element_type, element_type, neo_hooke, neo_hooke_stress(0.5, stretch))
             for element_type in ("S4", "S4R", "S8R", "S3", "S6")]
    cases.append(("Ogden_S8R", "S8R", ogden, ogden_stress([(0.6, 1.3), (0.001, 5.0), (-0.01, -2.0)], stretch)))
    expected_lateral = 1 / math.sqrt(stretch) - 1
    for name, element_type, prop, expected in cases:
        stress, across, lateral = solve_shell_uniaxial(name, element_type, prop, stretch, work)
        print(name + ": S11 = %.5f, closed form %.5f, S22 = %.2e, lateral strain %.5f, closed form %.5f" %
              (stress, expected, across, lateral, expected_lateral))
        check(abs(stress - expected) <= 0.01 * abs(expected),
              name + ": the axial Cauchy stress " + str(stress) + " differs from the closed form " + str(expected))
        check(abs(across) <= 0.01 * abs(expected), name + ": the plate must carry no lateral stress: " + str(across))
        check(abs(lateral - expected_lateral) <= 0.01 * abs(expected_lateral),
              name + ": the lateral contraction " + str(lateral) + " is not nearly incompressible " +
              str(expected_lateral))


def main():
    check(pmx.model.is_open(), "a model must be open")
    clean()
    work = tempfile.mkdtemp(prefix="pytest_hyper_")
    try:
        test_makers()
        test_refusals()
        test_solver_input()
        test_import()
        test_uniaxial(work)
        test_curves(work)
        test_shells(work)
    finally:
        clean()
        shutil.rmtree(work, ignore_errors=True)
    print("TEST PASSED")


main()
