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
using System.Runtime.Serialization;
using CaeGlobals;
using DynamicTypeDescriptor;

namespace CaeModel
{
    [PmxType(3290)]
    public enum HyperelasticModel
    {
        [StandardValue("NeoHooke", DisplayName = "Neo-Hooke",
                       Description = "The reduced polynomial strain energy of the first order.")]
        NeoHooke,
        [StandardValue("MooneyRivlin", DisplayName = "Mooney-Rivlin",
                       Description = "The polynomial strain energy of the first order.")]
        MooneyRivlin,
        [StandardValue("Yeoh", DisplayName = "Yeoh",
                       Description = "The reduced polynomial strain energy of the third order.")]
        Yeoh,
        [StandardValue("ArrudaBoyce", DisplayName = "Arruda-Boyce",
                       Description = "The eight chain strain energy defined by the shear modulus and the locking " +
                                     "stretch.")]
        ArrudaBoyce,
        [StandardValue("Ogden", DisplayName = "Ogden",
                       Description = "The strain energy in the principal stretches of the order 1 to 3.")]
        Ogden,
        [StandardValue("Polynomial", DisplayName = "Polynomial",
                       Description = "The strain energy in both deviatoric invariants of the order 1 to 3.")]
        Polynomial,
        [StandardValue("ReducedPolynomial", DisplayName = "Reduced polynomial",
                       Description = "The strain energy in the first deviatoric invariant of the order 1 to 3.")]
        ReducedPolynomial
    }

    [PmxType(3291)]
    public class Hyperelastic : MaterialProperty
    {
        // Variables                                                                                                                
        public const string C10 = "C10";
        public const string C01 = "C01";
        public const string C20 = "C20";
        public const string C11 = "C11";
        public const string C02 = "C02";
        public const string C30 = "C30";
        public const string C21 = "C21";
        public const string C12 = "C12";
        public const string C03 = "C03";
        public const string Mu = "Mu";
        public const string LambdaM = "LambdaM";
        public const string Mu1 = "Mu1";
        public const string Alpha1 = "Alpha1";
        public const string Mu2 = "Mu2";
        public const string Alpha2 = "Alpha2";
        public const string Mu3 = "Mu3";
        public const string Alpha3 = "Alpha3";
        public const string D1 = "D1";
        public const string D2 = "D2";
        public const string D3 = "D3";
        public const int MaxOrder = 3;
        public static readonly string[] AllCoefficientNames = new string[] { C10, C01, C20, C11, C02, C30, C21, C12, C03,
                                                                             Mu, LambdaM, Mu1, Alpha1, Mu2, Alpha2,
                                                                             Mu3, Alpha3, D1, D2, D3 };
        [PmxKey(0)] private HyperelasticModel _model;
        [PmxKey(1)] private int _order;
        [PmxKey(2)] private EquationContainer[][] _coefficientsTemp;


        // Properties                                                                                                               
        public HyperelasticModel Model { get { return _model; } }
        public int Order { get { return _order; } }
        public string[] CoefficientNames { get { return GetCoefficientNames(_model, _order); } }
        public int TemperatureId { get { return CoefficientNames.Length; } }
        public EquationContainer[][] CoefficientsTemp
        {
            get { return _coefficientsTemp; }
            set { SetCoefficientsTemp(value); }
        }


        // Constructors                                                                                                             
        public Hyperelastic(HyperelasticModel model, int order, double[][] coefficientsTemp)
        {
            SetModel(model, order);
            SetCoefficientsTemp(coefficientsTemp, false);
        }
        public Hyperelastic(HyperelasticModel model, int order, EquationContainer[][] coefficientsTemp)
        {
            SetModel(model, order);
            SetCoefficientsTemp(coefficientsTemp, false);
        }


        // Static methods                                                                                                           
        public static bool HasOrder(HyperelasticModel model)
        {
            return model == HyperelasticModel.Ogden ||
                   model == HyperelasticModel.Polynomial ||
                   model == HyperelasticModel.ReducedPolynomial;
        }
        public static string[] GetCoefficientNames(HyperelasticModel model, int order)
        {
            if (!HasOrder(model)) order = 1;
            if (order < 1 || order > MaxOrder)
                throw new CaeException("The order of the hyperelastic strain energy must be 1, 2 or 3.");
            //
            switch (model)
            {
                case HyperelasticModel.NeoHooke:
                    return new string[] { C10, D1 };
                case HyperelasticModel.MooneyRivlin:
                    return new string[] { C10, C01, D1 };
                case HyperelasticModel.Yeoh:
                    return new string[] { C10, C20, C30, D1, D2, D3 };
                case HyperelasticModel.ArrudaBoyce:
                    return new string[] { Mu, LambdaM, D1 };
                case HyperelasticModel.Ogden:
                    if (order == 1) return new string[] { Mu1, Alpha1, D1 };
                    if (order == 2) return new string[] { Mu1, Alpha1, Mu2, Alpha2, D1, D2 };
                    return new string[] { Mu1, Alpha1, Mu2, Alpha2, Mu3, Alpha3, D1, D2, D3 };
                case HyperelasticModel.Polynomial:
                    if (order == 1) return new string[] { C10, C01, D1 };
                    if (order == 2) return new string[] { C10, C01, C20, C11, C02, D1, D2 };
                    return new string[] { C10, C01, C20, C11, C02, C30, C21, C12, C03, D1, D2, D3 };
                case HyperelasticModel.ReducedPolynomial:
                    if (order == 1) return new string[] { C10, D1 };
                    if (order == 2) return new string[] { C10, C20, D1, D2 };
                    return new string[] { C10, C20, C30, D1, D2, D3 };
                default:
                    throw new NotSupportedException();
            }
        }
        public static bool IsCompressibility(string coefficientName)
        {
            return coefficientName == D1 || coefficientName == D2 || coefficientName == D3;
        }
        public static bool IsDimensionless(string coefficientName)
        {
            return coefficientName == LambdaM || coefficientName == Alpha1 || coefficientName == Alpha2 ||
                   coefficientName == Alpha3;
        }
        public static Type GetConverterType(string coefficientName)
        {
            if (IsCompressibility(coefficientName)) return typeof(StringCompressibilityConverter);
            else if (IsDimensionless(coefficientName)) return typeof(StringDoubleConverter);
            else return typeof(StringPressureConverter);
        }
        public static string GetDisplayName(string coefficientName)
        {
            switch (coefficientName)
            {
                case Mu: return "μ";
                case LambdaM: return "λm";
                case Mu1: return "μ1";
                case Alpha1: return "α1";
                case Mu2: return "μ2";
                case Alpha2: return "α2";
                case Mu3: return "μ3";
                case Alpha3: return "α3";
                default: return coefficientName;
            }
        }
        public static string GetKeywordName(HyperelasticModel model)
        {
            switch (model)
            {
                case HyperelasticModel.NeoHooke: return "Neo Hooke";
                case HyperelasticModel.MooneyRivlin: return "Mooney-Rivlin";
                case HyperelasticModel.Yeoh: return "Yeoh";
                case HyperelasticModel.ArrudaBoyce: return "Arruda-Boyce";
                case HyperelasticModel.Ogden: return "Ogden";
                case HyperelasticModel.Polynomial: return "Polynomial";
                case HyperelasticModel.ReducedPolynomial: return "Reduced Polynomial";
                default: throw new NotSupportedException();
            }
        }
        public static EquationContainer CreateContainer(string coefficientName, double value)
        {
            return new EquationContainer(GetConverterType(coefficientName), value);
        }


        // Methods                                                                                                                  
        [OnDeserialized]
        private void RestoreEquationCallbacks(StreamingContext context)
        {
            SetCoefficientsTemp(_coefficientsTemp, false);
        }
        private void SetModel(HyperelasticModel model, int order)
        {
            if (!HasOrder(model)) order = 1;
            GetCoefficientNames(model, order);
            //
            _model = model;
            _order = order;
        }
        private void SetCoefficientsTemp(double[][] value, bool checkEquation = true)
        {
            string[] names = CoefficientNames;
            CheckDataSize(value == null ? null : Array.ConvertAll(value, row => row == null ? -1 : row.Length),
                          names.Length + 1);
            EquationContainer[][] coefficientsTemp = new EquationContainer[value.Length][];
            //
            for (int i = 0; i < value.Length; i++)
            {
                coefficientsTemp[i] = new EquationContainer[names.Length + 1];
                for (int j = 0; j < names.Length; j++) coefficientsTemp[i][j] = CreateContainer(names[j], value[i][j]);
                coefficientsTemp[i][names.Length] =
                    new EquationContainer(typeof(StringTemperatureConverter), value[i][names.Length]);
            }
            SetCoefficientsTemp(coefficientsTemp, checkEquation);
        }
        private void SetCoefficientsTemp(EquationContainer[][] value, bool checkEquation = true)
        {
            string[] names = CoefficientNames;
            CheckDataSize(value == null ? null : Array.ConvertAll(value, row => row == null ? -1 : row.Length),
                          names.Length + 1);
            //
            Func<double, double>[] checkValues = new Func<double, double>[names.Length + 1];
            for (int i = 0; i < names.Length; i++)
            {
                if (IsCompressibility(names[i])) checkValues[i] = CheckNonNegative;
                else checkValues[i] = CheckFinite;
            }
            checkValues[names.Length] = CheckFinite;
            EquationContainer.SetAndCheck(ref _coefficientsTemp, value, checkValues, checkEquation);
        }
        private void CheckDataSize(int[] rowLengths, int numberOfValues)
        {
            if (rowLengths == null || rowLengths.Length == 0)
                throw new CaeException("At least one hyperelastic data point must be defined.");
            //
            for (int i = 0; i < rowLengths.Length; i++)
            {
                if (rowLengths[i] != numberOfValues)
                    throw new CaeException("Each " + GetKeywordName(_model).ToLower() + " hyperelastic data point " +
                                           "must contain " + numberOfValues + " values: " +
                                           string.Join(", ", CoefficientNames) + " and the temperature.");
            }
        }
        private double CheckFinite(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new CaeException("The value must be finite.");
            else return value;
        }
        private double CheckNonNegative(double value)
        {
            CheckFinite(value);
            if (value < 0) throw new CaeException("The compressibility must not be negative.");
            else return value;
        }
        public double GetValue(int rowId, string coefficientName)
        {
            int id = Array.IndexOf(CoefficientNames, coefficientName);
            if (id < 0) return 0;
            else return _coefficientsTemp[rowId][id].Value;
        }
        public double GetInitialShearModulus(int rowId)
        {
            return GetInitialShearModulus(GetCoefficientValues(rowId));
        }
        private double GetInitialShearModulus(double[] values)
        {
            switch (_model)
            {
                case HyperelasticModel.NeoHooke:
                case HyperelasticModel.Yeoh:
                case HyperelasticModel.ReducedPolynomial:
                    return 2 * GetCoefficient(values, C10);
                case HyperelasticModel.MooneyRivlin:
                case HyperelasticModel.Polynomial:
                    return 2 * (GetCoefficient(values, C10) + GetCoefficient(values, C01));
                case HyperelasticModel.ArrudaBoyce:
                    return GetCoefficient(values, Mu);
                case HyperelasticModel.Ogden:
                    return GetCoefficient(values, Mu1) + GetCoefficient(values, Mu2) + GetCoefficient(values, Mu3);
                default:
                    throw new NotSupportedException();
            }
        }
        // The initial Poisson's ratio of the first compressibility the solver uses, about 0.475 for a zero one
        public double GetInitialPoissonsRatio(int rowId)
        {
            double[] values = GetSolverValues(rowId);
            double shearModulus = GetInitialShearModulus(values);
            if (shearModulus <= 0) return 0.475;
            //
            double bulkModulus = 2 / GetCoefficient(values, D1);
            return (3 * bulkModulus - 2 * shearModulus) / (2 * (3 * bulkModulus + shearModulus));
        }
        public double GetInitialYoungsModulus(int rowId)
        {
            return 2 * GetInitialShearModulus(rowId) * (1 + GetInitialPoissonsRatio(rowId));
        }
        // The values of the coefficients of a data point at their position in AllCoefficientNames, with 0 for those the
        // model does not have
        private double[] GetCoefficientValues(int rowId)
        {
            string[] names = CoefficientNames;
            double[] values = new double[AllCoefficientNames.Length];
            for (int i = 0; i < names.Length; i++)
                values[Array.IndexOf(AllCoefficientNames, names[i])] = _coefficientsTemp[rowId][i].Value;
            return values;
        }
        // The values of the coefficients with the compressibilities the solver uses: a zero one of the model is replaced
        // by the power of the term of 0.1 over the initial shear modulus, and those the model does not have stay 0
        private double[] GetSolverValues(int rowId)
        {
            string[] names = CoefficientNames;
            double[] values = GetCoefficientValues(rowId);
            double defaultCompressibility = 0.1 / GetInitialShearModulus(values);
            string[] compressibilities = new string[] { D1, D2, D3 };
            for (int i = 0; i < compressibilities.Length; i++)
            {
                int id = Array.IndexOf(AllCoefficientNames, compressibilities[i]);
                if (Array.IndexOf(names, compressibilities[i]) >= 0 && values[id] <= 0)
                    values[id] = Math.Pow(defaultCompressibility, i + 1);
            }
            return values;
        }
        private static double GetCoefficient(double[] values, string coefficientName)
        {
            return values[Array.IndexOf(AllCoefficientNames, coefficientName)];
        }
        // The stresses in the homogeneous deformation of a test at the stretches of the loaded direction: the free
        // direction contracts until its stress vanishes, the nominal stress is the force per undeformed area and the
        // true stress the force per deformed area
        public double[] GetTestStresses(HyperelasticTestMode mode, double[] stretches, int rowId, bool trueStress)
        {
            double[] values = GetSolverValues(rowId);
            double[] stresses = new double[stretches.Length];
            for (int i = 0; i < stretches.Length; i++) stresses[i] = GetTestStress(mode, stretches[i], values, trueStress);
            return stresses;
        }
        // The principal stress of the loaded direction less that of the free one, in which the volumetric stresses
        // cancel exactly
        private double GetTestStress(HyperelasticTestMode mode, double stretch, double[] values, bool trueStress)
        {
            if (!(stretch > 0) || double.IsInfinity(stretch)) throw new CaeException("The stretch must be larger than 0.");
            //
            double freeStretch = FindFreeStretch(mode, stretch, values);
            if (double.IsNaN(freeStretch)) return double.NaN;
            //
            double[] stretches = GetTestStretches(mode, stretch, freeStretch);
            double[] stresses = GetPrincipalStresses(stretches, values);
            double stress = stresses[0] - stresses[2];
            return trueStress ? stress : stress * stretches[1] * stretches[2];
        }
        private static double[] GetTestStretches(HyperelasticTestMode mode, double stretch, double freeStretch)
        {
            switch (mode)
            {
                case HyperelasticTestMode.Uniaxial: return new double[] { stretch, freeStretch, freeStretch };
                case HyperelasticTestMode.Equibiaxial: return new double[] { stretch, stretch, freeStretch };
                case HyperelasticTestMode.PureShear: return new double[] { stretch, 1, freeStretch };
                default: throw new NotSupportedException();
            }
        }
        private static double GetIncompressibleFreeStretch(HyperelasticTestMode mode, double stretch)
        {
            switch (mode)
            {
                case HyperelasticTestMode.Uniaxial: return 1 / Math.Sqrt(stretch);
                case HyperelasticTestMode.Equibiaxial: return 1 / (stretch * stretch);
                case HyperelasticTestMode.PureShear: return 1 / stretch;
                default: throw new NotSupportedException();
            }
        }
        // The stretch of the free direction at which its stress vanishes, or NaN where none is found. The root nearest
        // to the stretch of the incompressible material is bracketed by steps to both sides of it, each half as long
        // again as the one before, and then found by the Illinois variant of the regula falsi
        private double FindFreeStretch(HyperelasticTestMode mode, double stretch, double[] values)
        {
            const double firstLogStep = 1E-3;
            const double logStepGrowth = 1.5;
            const int maxSteps = 22;
            const int maxIterations = 200;
            Func<double, double> getFreeStress = x => GetPrincipalStresses(GetTestStretches(mode, stretch, x), values)[2];
            double guess = GetIncompressibleFreeStretch(mode, stretch);
            double guessStress = getFreeStress(guess);
            if (double.IsNaN(guessStress)) return double.NaN;
            if (guessStress == 0) return guess;
            //
            double a = double.NaN;
            double b = double.NaN;
            double fa = double.NaN;
            double fb = double.NaN;
            double lower = guess;
            double lowerStress = guessStress;
            double upper = guess;
            double upperStress = guessStress;
            double logStep = firstLogStep;
            for (int i = 0; i < maxSteps; i++)
            {
                double factor = Math.Exp(logStep);
                double next = upper * factor;
                double nextStress = getFreeStress(next);
                if (nextStress == 0) return next;
                if (nextStress * upperStress < 0)
                {
                    a = upper;
                    fa = upperStress;
                    b = next;
                    fb = nextStress;
                    break;
                }
                upper = next;
                upperStress = nextStress;
                //
                next = lower / factor;
                nextStress = getFreeStress(next);
                if (nextStress == 0) return next;
                if (nextStress * lowerStress < 0)
                {
                    a = next;
                    fa = nextStress;
                    b = lower;
                    fb = lowerStress;
                    break;
                }
                lower = next;
                lowerStress = nextStress;
                logStep *= logStepGrowth;
            }
            if (double.IsNaN(a)) return double.NaN;
            //
            int side = 0;
            double root = a;
            for (int i = 0; i < maxIterations; i++)
            {
                double previousRoot = root;
                root = (a * fb - b * fa) / (fb - fa);
                double rootStress = getFreeStress(root);
                if (double.IsNaN(rootStress)) return double.NaN;
                if (rootStress == 0 || Math.Abs(root - previousRoot) <= 1E-14 * root) return root;
                //
                if (rootStress * fb > 0)
                {
                    b = root;
                    fb = rootStress;
                    if (side == -1) fa /= 2;
                    side = -1;
                }
                else
                {
                    a = root;
                    fa = rootStress;
                    if (side == 1) fb /= 2;
                    side = 1;
                }
            }
            return root;
        }
        // The Cauchy stresses of the principal stretches from the deviatoric stresses of the isochoric stretches and
        // the volumetric stress of the volume ratio
        private double[] GetPrincipalStresses(double[] stretches, double[] values)
        {
            double volumeRatio = stretches[0] * stretches[1] * stretches[2];
            double[] kirchhoffStresses = _model == HyperelasticModel.Ogden ?
                                         GetOgdenKirchhoffStresses(stretches, volumeRatio, values) :
                                         GetInvariantKirchhoffStresses(stretches, volumeRatio, values);
            double mean = (kirchhoffStresses[0] + kirchhoffStresses[1] + kirchhoffStresses[2]) / 3;
            double volumetricStress = GetVolumetricStress(volumeRatio, values);
            double[] stresses = new double[3];
            for (int i = 0; i < 3; i++) stresses[i] = (kirchhoffStresses[i] - mean) / volumeRatio + volumetricStress;
            //
            return stresses;
        }
        private double[] GetInvariantKirchhoffStresses(double[] stretches, double volumeRatio, double[] values)
        {
            double isochoricFactor = Math.Pow(volumeRatio, -2.0 / 3.0);
            double[] isochoricStretches2 = new double[3];
            for (int i = 0; i < 3; i++) isochoricStretches2[i] = isochoricFactor * stretches[i] * stretches[i];
            double firstInvariant = isochoricStretches2[0] + isochoricStretches2[1] + isochoricStretches2[2];
            double secondInvariant = isochoricStretches2[0] * isochoricStretches2[1] +
                                     isochoricStretches2[1] * isochoricStretches2[2] +
                                     isochoricStretches2[2] * isochoricStretches2[0];
            double dWdI1;
            double dWdI2;
            GetStrainEnergyDerivatives(firstInvariant, secondInvariant, values, out dWdI1, out dWdI2);
            double[] stresses = new double[3];
            for (int i = 0; i < 3; i++)
            {
                stresses[i] = 2 * ((dWdI1 + firstInvariant * dWdI2) * isochoricStretches2[i] -
                                   dWdI2 * isochoricStretches2[i] * isochoricStretches2[i]);
            }
            return stresses;
        }
        private void GetStrainEnergyDerivatives(double firstInvariant, double secondInvariant, double[] values,
                                                out double dWdI1, out double dWdI2)
        {
            if (_model == HyperelasticModel.ArrudaBoyce)
            {
                double[] arrudaBoyceFactors = new double[] { 1.0 / 2, 1.0 / 20, 11.0 / 1050, 19.0 / 7000, 519.0 / 673750 };
                double mu = GetCoefficient(values, Mu);
                double lockingStretch2 = Math.Pow(GetCoefficient(values, LambdaM), 2);
                dWdI1 = 0;
                for (int i = 0; i < arrudaBoyceFactors.Length; i++)
                    dWdI1 += mu * (i + 1) * arrudaBoyceFactors[i] * Math.Pow(firstInvariant, i) / Math.Pow(lockingStretch2, i);
                dWdI2 = 0;
                return;
            }
            double a = firstInvariant - 3;
            double b = secondInvariant - 3;
            double c10 = GetCoefficient(values, C10);
            double c01 = GetCoefficient(values, C01);
            double c20 = GetCoefficient(values, C20);
            double c11 = GetCoefficient(values, C11);
            double c02 = GetCoefficient(values, C02);
            double c30 = GetCoefficient(values, C30);
            double c21 = GetCoefficient(values, C21);
            double c12 = GetCoefficient(values, C12);
            double c03 = GetCoefficient(values, C03);
            dWdI1 = c10 + 2 * c20 * a + c11 * b + 3 * c30 * a * a + 2 * c21 * a * b + c12 * b * b;
            dWdI2 = c01 + c11 * a + 2 * c02 * b + c21 * a * a + 2 * c12 * a * b + 3 * c03 * b * b;
        }
        private double[] GetOgdenKirchhoffStresses(double[] stretches, double volumeRatio, double[] values)
        {
            string[] mus = new string[] { Mu1, Mu2, Mu3 };
            string[] alphas = new string[] { Alpha1, Alpha2, Alpha3 };
            double isochoricFactor = Math.Pow(volumeRatio, -1.0 / 3.0);
            double[] stresses = new double[3];
            for (int i = 0; i < _order; i++)
            {
                double alpha = GetCoefficient(values, alphas[i]);
                if (alpha == 0) continue;
                //
                double factor = 2 * GetCoefficient(values, mus[i]) / alpha;
                for (int j = 0; j < 3; j++) stresses[j] += factor * Math.Pow(isochoricFactor * stretches[j], alpha);
            }
            return stresses;
        }
        // The volumetric stress of the compressibilities the solver uses, in which those the model does not have are 0
        private double GetVolumetricStress(double volumeRatio, double[] values)
        {
            if (_model == HyperelasticModel.ArrudaBoyce)
                return (volumeRatio - 1 / volumeRatio) / GetCoefficient(values, D1);
            //
            string[] compressibilities = new string[] { D1, D2, D3 };
            double stress = 0;
            for (int i = 0; i < compressibilities.Length; i++)
            {
                double compressibility = GetCoefficient(values, compressibilities[i]);
                if (compressibility > 0) stress += 2 * (i + 1) / compressibility * Math.Pow(volumeRatio - 1, 2 * i + 1);
            }
            return stress;
        }
        // The stretches nearest to 1, below and above it, from which the nominal stress of the test no longer grows
        // with the stretch, or NaN where it grows up to the end of the range. Past them the material is unstable
        public void GetStabilityLimits(HyperelasticTestMode mode, int rowId, double minStretch, double maxStretch,
                                       out double compressionLimit, out double tensionLimit)
        {
            if (!(minStretch > 0) || !(minStretch < 1) || !(maxStretch > 1) || double.IsInfinity(maxStretch))
                throw new CaeException("The stretch range must contain 1 and be larger than 0.");
            //
            double[] values = GetSolverValues(rowId);
            compressionLimit = FindStabilityLimit(mode, values, minStretch);
            tensionLimit = FindStabilityLimit(mode, values, maxStretch);
        }
        // The nominal stress is followed in steps of 1 % of the logarithmic stretch until it no longer grows, and its
        // maximum between the last two steps is then found by the golden section search
        private double FindStabilityLimit(HyperelasticTestMode mode, double[] values, double endStretch)
        {
            const double logStep = 1E-2;
            const double logTolerance = 1E-9;
            double direction = Math.Sign(endStretch - 1);
            double endLog = Math.Abs(Math.Log(endStretch));
            Func<double, double> getStress = x => direction * GetTestStress(mode, Math.Exp(direction * x), values, false);
            int stepCount = (int)Math.Ceiling(endLog / logStep);
            double secondPreviousLog = 0;
            double previousLog = 0;
            double previousStress = 0;
            for (int i = 1; i <= stepCount; i++)
            {
                double log = Math.Min(i * logStep, endLog);
                double stress = getStress(log);
                if (double.IsNaN(stress)) return Math.Exp(direction * previousLog);
                if (!(stress > previousStress))
                    return Math.Exp(direction * FindMaximum(getStress, secondPreviousLog, log, logTolerance));
                //
                secondPreviousLog = previousLog;
                previousLog = log;
                previousStress = stress;
            }
            return double.NaN;
        }
        private static double FindMaximum(Func<double, double> function, double a, double b, double tolerance)
        {
            double ratio = (Math.Sqrt(5) - 1) / 2;
            double c = b - ratio * (b - a);
            double d = a + ratio * (b - a);
            double fc = function(c);
            double fd = function(d);
            while (b - a > tolerance)
            {
                if (fc > fd)
                {
                    b = d;
                    d = c;
                    fd = fc;
                    c = b - ratio * (b - a);
                    fc = function(c);
                }
                else
                {
                    a = c;
                    c = d;
                    fc = fd;
                    d = a + ratio * (b - a);
                    fd = function(d);
                }
            }
            return (a + b) / 2;
        }
        private void CheckDataPoint(int rowId)
        {
            string dataPoint = _coefficientsTemp.Length == 1 ? "The hyperelastic material" :
                                                               "Hyperelastic data point " + (rowId + 1);
            if (GetInitialShearModulus(rowId) <= 0)
                throw new CaeException(dataPoint + " must have an initial shear modulus larger than 0.");
            //
            if (_model == HyperelasticModel.ArrudaBoyce && GetValue(rowId, LambdaM) <= 1)
                throw new CaeException(dataPoint + " must have a locking stretch larger than 1.");
            //
            if (_model == HyperelasticModel.Ogden)
            {
                string[] alphas = new string[] { Alpha1, Alpha2, Alpha3 };
                for (int i = 0; i < _order; i++)
                {
                    if (GetValue(rowId, alphas[i]) == 0)
                        throw new CaeException(dataPoint + " must have nonzero exponents α.");
                }
            }
        }
        public void CheckTemperatures()
        {
            int temperatureId = TemperatureId;
            for (int i = 1; i < _coefficientsTemp.Length; i++)
            {
                if (_coefficientsTemp[i][temperatureId].Value <= _coefficientsTemp[i - 1][temperatureId].Value)
                    throw new CaeException("Hyperelastic temperatures must be strictly increasing.");
            }
        }
        // IContainsEquations
        public override void CheckEquations()
        {
            for (int i = 0; i < _coefficientsTemp.Length; i++)
            {
                for (int j = 0; j < _coefficientsTemp[i].Length; j++) _coefficientsTemp[i][j].CheckEquation();
                CheckDataPoint(i);
            }
            CheckTemperatures();
        }
    }
}
