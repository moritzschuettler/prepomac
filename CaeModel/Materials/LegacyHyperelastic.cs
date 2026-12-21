using System;
using System.Runtime.Serialization;
using CaeGlobals;

namespace CaeModel
{
    // The hyperelastic materials of the macOS port and of the composites modeler of Yvan Blanchard before PrePoMax got its
    // own Hyperelastic property. They are only read from older files: Material replaces them after it was read.
    [PmxType(50070)]
    public abstract class LegacyHyperelastic : MaterialProperty
    {
        // Constructors                                                                                                             
        protected LegacyHyperelastic()
        {
        }
        protected LegacyHyperelastic(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
        }


        // Methods                                                                                                                  
        protected abstract HyperelasticModel Model { get; }
        protected abstract int Order { get; }
        protected abstract EquationContainer GetCoefficient(string coefficientName);
        public Hyperelastic Convert()
        {
            string[] names = Hyperelastic.GetCoefficientNames(Model, Order);
            EquationContainer[] row = new EquationContainer[names.Length + 1];
            for (int i = 0; i < names.Length; i++)
                row[i] = GetCoefficient(names[i]).CopyWithConverterType(Hyperelastic.GetConverterType(names[i]));
            row[names.Length] = new EquationContainer(typeof(StringTemperatureConverter), 0);
            return new Hyperelastic(Model, Order, new EquationContainer[][] { row });
        }
        public override void CheckEquations()
        {
            throw new NotSupportedException();
        }
    }

    // The Hyperelastic of the older files
    [PmxType(50032)]
    public class HyperelasticMooneyRivlin : LegacyHyperelastic
    {
        // Variables                                                                                                                
        [PmxKey(0)] private EquationContainer _c10;         //ISerializable
        [PmxKey(1)] private EquationContainer _c01;         //ISerializable
        [PmxKey(2)] private EquationContainer _d1;          //ISerializable


        // Constructors                                                                                                             
        public HyperelasticMooneyRivlin(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_c10": _c10 = (EquationContainer)entry.Value; break;
                    case "_c01": _c01 = (EquationContainer)entry.Value; break;
                    case "_d1": _d1 = (EquationContainer)entry.Value; break;
                    default: break;
                }
            }
        }


        // Methods                                                                                                                  
        protected override HyperelasticModel Model { get { return HyperelasticModel.MooneyRivlin; } }
        protected override int Order { get { return 1; } }
        protected override EquationContainer GetCoefficient(string coefficientName)
        {
            switch (coefficientName)
            {
                case Hyperelastic.C10: return _c10;
                case Hyperelastic.C01: return _c01;
                case Hyperelastic.D1: return _d1;
                default: throw new NotSupportedException();
            }
        }
    }

    [PmxType(50033)]
    public class HyperelasticNeoHooke : LegacyHyperelastic
    {
        // Variables                                                                                                                
        [PmxKey(0)] private EquationContainer _c10;         //ISerializable
        [PmxKey(1)] private EquationContainer _d1;          //ISerializable


        // Constructors                                                                                                             
        public HyperelasticNeoHooke(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_c10": _c10 = (EquationContainer)entry.Value; break;
                    case "_d1": _d1 = (EquationContainer)entry.Value; break;
                    default: break;
                }
            }
        }


        // Methods                                                                                                                  
        protected override HyperelasticModel Model { get { return HyperelasticModel.NeoHooke; } }
        protected override int Order { get { return 1; } }
        protected override EquationContainer GetCoefficient(string coefficientName)
        {
            switch (coefficientName)
            {
                case Hyperelastic.C10: return _c10;
                case Hyperelastic.D1: return _d1;
                default: throw new NotSupportedException();
            }
        }
    }

    [PmxType(50034)]
    public class HyperelasticOgden : LegacyHyperelastic
    {
        // Variables                                                                                                                
        [PmxKey(0)] private int _n;
        [PmxKey(1)] private EquationContainer _mu1;         //ISerializable
        [PmxKey(2)] private EquationContainer _alpha1;      //ISerializable
        [PmxKey(3)] private EquationContainer _d1;          //ISerializable
        [PmxKey(4)] private EquationContainer _mu2;         //ISerializable
        [PmxKey(5)] private EquationContainer _alpha2;      //ISerializable
        [PmxKey(6)] private EquationContainer _d2;          //ISerializable
        [PmxKey(7)] private EquationContainer _mu3;         //ISerializable
        [PmxKey(8)] private EquationContainer _alpha3;      //ISerializable
        [PmxKey(9)] private EquationContainer _d3;          //ISerializable


        // Constructors                                                                                                             
        public HyperelasticOgden(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_n": _n = (int)entry.Value; break;
                    case "_mu1": _mu1 = (EquationContainer)entry.Value; break;
                    case "_alpha1": _alpha1 = (EquationContainer)entry.Value; break;
                    case "_d1": _d1 = (EquationContainer)entry.Value; break;
                    case "_mu2": _mu2 = (EquationContainer)entry.Value; break;
                    case "_alpha2": _alpha2 = (EquationContainer)entry.Value; break;
                    case "_d2": _d2 = (EquationContainer)entry.Value; break;
                    case "_mu3": _mu3 = (EquationContainer)entry.Value; break;
                    case "_alpha3": _alpha3 = (EquationContainer)entry.Value; break;
                    case "_d3": _d3 = (EquationContainer)entry.Value; break;
                    default: break;
                }
            }
        }


        // Methods                                                                                                                  
        protected override HyperelasticModel Model { get { return HyperelasticModel.Ogden; } }
        protected override int Order { get { return Math.Max(1, Math.Min(_n, Hyperelastic.MaxOrder)); } }
        protected override EquationContainer GetCoefficient(string coefficientName)
        {
            switch (coefficientName)
            {
                case Hyperelastic.Mu1: return _mu1;
                case Hyperelastic.Alpha1: return _alpha1;
                case Hyperelastic.D1: return _d1;
                case Hyperelastic.Mu2: return _mu2;
                case Hyperelastic.Alpha2: return _alpha2;
                case Hyperelastic.D2: return _d2;
                case Hyperelastic.Mu3: return _mu3;
                case Hyperelastic.Alpha3: return _alpha3;
                case Hyperelastic.D3: return _d3;
                default: throw new NotSupportedException();
            }
        }
    }
}
