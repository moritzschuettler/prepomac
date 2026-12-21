// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using CaeGlobals;
using CaeModel;
using System;
using System.Collections.Generic;
using System.Linq;

namespace APIs.Python
{
    // A material property made by pmx.create or read back from a material. Its values are reported under the
    // names of the pmx.create arguments, in the form those arguments take them, so that
    // pmx.create.<property_type>(**property.get_values()) makes the same property again.
    public class MaterialPropertyAPI : DetachedPartAPI
    {
        // Variables
        private static readonly Dictionary<Type, string> PropertyTypes = new Dictionary<Type, string>
        {
            { typeof(Elastic), "elastic" },
            { typeof(Density), "density" },
            { typeof(ElasticWithDensity), "elastic_with_density" },
            { typeof(ElasticEngineeringConstants), "elastic_engineering_constants" },
            { typeof(ElasticLamina), "elastic_lamina" },
            { typeof(Hyperelastic), "hyperelastic" },
            { typeof(Plastic), "plastic" },
            { typeof(SlipWear), "slip_wear" },
            { typeof(CompositeStrength), "composite_strength" },
            { typeof(SpecificHeat), "specific_heat" },
            { typeof(ThermalConductivity), "thermal_conductivity" },
            { typeof(ThermalExpansion), "thermal_expansion" }
        };
        private readonly MaterialProperty _property;


        // Properties
        [PythonAPI("The property type, named after the pmx.create method that makes it, for example elastic.",
                   Returns = "str")]
        public string property_type { get { return GetPropertyType(_property); } }


        // Constructors
        internal MaterialPropertyAPI(MaterialProperty property)
        {
            _property = property;
        }


        // Static methods
        internal static string GetPropertyType(MaterialProperty property)
        {
            string propertyType;
            if (PropertyTypes.TryGetValue(property.GetType(), out propertyType)) return propertyType;
            //
            throw new PythonAPIException("The material property " + property.GetType().Name + " is not made by " +
                                         "any pmx.create method.");
        }
        // A table holds a single row whose temperature is zero when the property was given as plain numbers
        private static void AddColumns(Dictionary<string, object> values, EquationContainer[][] table,
                                       params string[] argumentNames)
        {
            EquationContainer temperature = table.Length == 1 ? table[0][table[0].Length - 1] : null;
            if (temperature != null && !temperature.IsEquation() && temperature.Value == 0)
            {
                for (int i = 0; i < argumentNames.Length; i++) values[argumentNames[i]] = ToValue(table[0][i]);
            }
            else values[argumentNames[0]] = ToTable(table);
        }
        // A value entered as an expression is read back as that expression, with its leading equals sign, so that
        // the maker it goes back into keeps it an expression
        private static object ToValue(EquationContainer value)
        {
            if (value.IsEquation()) return value.String;
            //
            return value.Value;
        }
        // A table with an expression in it is a list of rows, its plain values numbers, because a NumericArray
        // holds numbers only
        private static object ToTable(EquationContainer[][] table)
        {
            bool hasEquation = false;
            foreach (EquationContainer[] row in table)
            {
                foreach (EquationContainer value in row) hasEquation |= value.IsEquation();
            }
            if (!hasEquation) return ToNumericTable(table);
            //
            object[] rows = new object[table.Length];
            for (int i = 0; i < table.Length; i++)
            {
                object[] row = new object[table[i].Length];
                for (int j = 0; j < row.Length; j++) row[j] = ToValue(table[i][j]);
                rows[i] = PythonListConverter.ToPythonList(row);
            }
            //
            return PythonListConverter.ToPythonList(rows);
        }
        private static NumericArrayAPI ToNumericTable(EquationContainer[][] table)
        {
            int columnCount = table.Length == 0 ? 0 : table[0].Length;
            double[,] values = new double[table.Length, columnCount];
            for (int row = 0; row < table.Length; row++)
            {
                for (int column = 0; column < columnCount; column++) values[row, column] = table[row][column].Value;
            }
            //
            return new NumericArrayAPI(values);
        }


        // Methods
        // A property given as plain numbers returns them one by one, and a table returns its rows, the last value of
        // every row being the temperature, under the first argument
        protected override Dictionary<string, object> GetValues()
        {
            Dictionary<string, object> values = new Dictionary<string, object>();
            if (_property is Density density) AddColumns(values, density.DensityTemp, "density");
            else if (_property is ElasticWithDensity elasticWithDensity)
            {
                values["youngs_modulus"] = ToValue(elasticWithDensity.YoungsModulus);
                values["poissons_ratio"] = ToValue(elasticWithDensity.PoissonsRatio);
                values["density"] = ToValue(elasticWithDensity.Density);
            }
            else if (_property is Elastic elastic)
                AddColumns(values, elastic.YoungsPoissonsTemp, "youngs_modulus", "poissons_ratio");
            else if (_property is ElasticEngineeringConstants engineeringConstants)
                values["constants"] = ToTable(engineeringConstants.EngineeringConstantsTemp);
            else if (_property is ElasticLamina lamina) values["constants"] = ToTable(lamina.LaminaConstantsTemp);
            else if (_property is Hyperelastic hyperelastic)
            {
                values["model"] = hyperelastic.Model.ToString();
                values["coefficients"] = ToTable(hyperelastic.CoefficientsTemp);
                values["order"] = hyperelastic.Order;
            }
            else if (_property is Plastic plastic)
            {
                values["stress_strain"] = ToTable(plastic.StressStrainTemp);
                values["hardening"] = plastic.Hardening.ToString();
            }
            else if (_property is SlipWear slipWear)
            {
                values["hardness"] = ToValue(slipWear.Hardness);
                values["wear_coefficient"] = ToValue(slipWear.WearCoefficient);
            }
            else if (_property is CompositeStrength strength)
            {
                values["tensile_strength_1"] = ToValue(strength.TensileStrength1);
                values["compressive_strength_1"] = ToValue(strength.CompressiveStrength1);
                values["tensile_strength_2"] = ToValue(strength.TensileStrength2);
                values["compressive_strength_2"] = ToValue(strength.CompressiveStrength2);
                values["shear_strength_12"] = ToValue(strength.ShearStrength12);
                values["shear_strength_23"] = ToValue(strength.ShearStrength23);
                values["tsai_wu_coefficient"] = ToValue(strength.TsaiWuCoefficient);
            }
            else if (_property is SpecificHeat specificHeat)
                AddColumns(values, specificHeat.SpecificHeatTemp, "specific_heat");
            else if (_property is ThermalConductivity thermalConductivity)
                AddColumns(values, thermalConductivity.ThermalConductivityTemp, "thermal_conductivity");
            else if (_property is ThermalExpansion thermalExpansion)
            {
                AddColumns(values, thermalExpansion.ThermalExpansionTemp, "thermal_expansion");
                values["zero_temperature"] = ToValue(thermalExpansion.ZeroTemperature);
            }
            else GetPropertyType(_property);
            //
            return values;
        }
        protected override string GetTypeName()
        {
            return "MaterialProperty";
        }
        protected override string GetMakerName()
        {
            return GetPropertyType(_property);
        }
        protected override string GetPartDescription()
        {
            return GetPropertyType(_property) + " material property";
        }
        internal MaterialProperty GetPropertyCopy()
        {
            return _property.DeepClone();
        }
        [PythonAPI("Returns the stresses of a hyperelastic property in a test, Uniaxial, Equibiaxial or PureShear, at " +
                   "the stretches of the loaded direction. The free directions contract until their stress vanishes, " +
                   "with the compressibilities the solver uses, which replaces a D1 of 0 with 0.1 over the initial " +
                   "shear modulus and a D2 or D3 of 0 with its square or cube. The nominal stress is the force per " +
                   "undeformed area and the true stress the force per deformed area. The row selects the data point " +
                   "of a temperature dependent property.",
                   Arguments = "test: str, stretches: list[float], true_stress: bool = False, row: int = 0",
                   Returns = "list[float]",
                   Example = "rubber = pmx.create.hyperelastic('NeoHooke', [[0.5, 0, 0]])\n" +
                             "rubber.get_test_stresses('Uniaxial', [1.0, 1.5, 2.0])")]
        public object get_test_stresses(object test, object stretches, object true_stress = null, object row = null)
        {
            Hyperelastic hyperelastic = GetHyperelastic("get_test_stresses");
            HyperelasticTestMode mode = PythonValueConverter.ToEnum<HyperelasticTestMode>(
                PythonValueConverter.ToText(test, "test", false), "test");
            double[] stretchValues = PythonDoubleListConverter.ToFiniteDoubleArray(stretches, "stretches");
            bool trueStress = PythonValueConverter.ToBoolOrDefault(true_stress, false, "true_stress");
            int rowId = GetRowId(hyperelastic, row);
            for (int i = 0; i < stretchValues.Length; i++)
            {
                if (!(stretchValues[i] > 0))
                    throw new PythonAPIException("The argument 'stretches' must contain values larger than 0.");
            }
            //
            return PythonListConverter.ToPythonList(hyperelastic.GetTestStresses(mode, stretchValues, rowId, trueStress));
        }
        [PythonAPI("Returns the stretches nearest to 1, below and above it, from which the nominal stress of a " +
                   "hyperelastic property in a test, Uniaxial, Equibiaxial or PureShear, no longer grows with the " +
                   "stretch. Past them the material is unstable. A limit is None where the stress grows over the " +
                   "whole range from min_stretch to max_stretch. The limits are found to a relative precision of " +
                   "1e-6.",
                   Arguments = "test: str, row: int = 0, min_stretch: float = 0.1, max_stretch: float = 10",
                   Returns = "list[float | None]",
                   Example = "rubber = pmx.create.hyperelastic('Polynomial', [[0.4, 0.1, -0.02, 0, 0, 0, 0, 0]], " +
                             "order=2)\n" +
                             "compression_limit, tension_limit = rubber.get_stability_limits('Uniaxial')")]
        public object get_stability_limits(object test, object row = null, object min_stretch = null,
                                           object max_stretch = null)
        {
            Hyperelastic hyperelastic = GetHyperelastic("get_stability_limits");
            HyperelasticTestMode mode = PythonValueConverter.ToEnum<HyperelasticTestMode>(
                PythonValueConverter.ToText(test, "test", false), "test");
            int rowId = GetRowId(hyperelastic, row);
            double minStretch = min_stretch == null ? 0.1 : PythonValueConverter.ToFiniteDouble(min_stretch, "min_stretch");
            double maxStretch = max_stretch == null ? 10 : PythonValueConverter.ToFiniteDouble(max_stretch, "max_stretch");
            if (!(minStretch > 0) || !(minStretch < 1))
                throw new PythonAPIException("The argument 'min_stretch' must be larger than 0 and smaller than 1.");
            if (!(maxStretch > 1))
                throw new PythonAPIException("The argument 'max_stretch' must be larger than 1.");
            //
            double compressionLimit;
            double tensionLimit;
            hyperelastic.GetStabilityLimits(mode, rowId, minStretch, maxStretch, out compressionLimit, out tensionLimit);
            object[] limits = new object[] { double.IsNaN(compressionLimit) ? null : (object)compressionLimit,
                                             double.IsNaN(tensionLimit) ? null : (object)tensionLimit };
            return PythonListConverter.ToPythonList(limits);
        }
        private Hyperelastic GetHyperelastic(string methodName)
        {
            Hyperelastic hyperelastic = _property as Hyperelastic;
            if (hyperelastic == null)
                throw new PythonAPIException("The method " + methodName + " is available only for a hyperelastic " +
                                             "property, not for the " + GetPropertyType(_property) + " property.");
            return hyperelastic;
        }
        private static int GetRowId(Hyperelastic hyperelastic, object row)
        {
            int rowId = PythonValueConverter.ToIntOrDefault(row, 0, "row");
            int rowCount = hyperelastic.CoefficientsTemp.Length;
            if (rowId < 0 || rowId >= rowCount)
                throw new PythonAPIException("The argument 'row' must be from 0 to " + (rowCount - 1) + ".");
            return rowId;
        }
        public override string ToString()
        {
            return "MaterialProperty(type=" + GetPropertyType(_property) +
                   string.Concat(GetValues().Select(entry => ", " + entry.Key + "=" + FormatValue(entry.Value))) +
                   ")";
        }
    }
}
