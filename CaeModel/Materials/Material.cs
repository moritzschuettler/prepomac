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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.Serialization;
using CaeMesh;
using System.ComponentModel;
using CaeGlobals;

namespace CaeModel
{
    [PmxType(50036)]
    public enum CompositeMaterialType
    {
        None,
        Unidirectional,
        Biaxial,
        Triaxial,
        NCF
    }

    [PmxType(3180)]
    public class Material : NamedClass
    {
        // Variables
        [PmxKey(0)] private string _description;
        [PmxKey(1)] private bool _temperatureDependent;
        [PmxKey(900)] private CompositeMaterialType _compositeMaterialType;
        [PmxKey(901)] private double? _width;
        [PmxKey(2)] private List<MaterialProperty> _properties;


        // Properties
        public string Description { get { return _description; } set { _description = value; } }
        public bool TemperatureDependent { get { return _temperatureDependent; } set { _temperatureDependent = value; } }
        public CompositeMaterialType CompositeMaterialType
        {
            get { return _compositeMaterialType; }
            set { _compositeMaterialType = value; }
        }
        // Tow / tape / fabric width of a composite material; null when it is not defined
        public double? Width
        {
            get { return _width; }
            set { _width = value; }
        }
        public List<MaterialProperty> Properties { get { return _properties; } }


        // Constructors
        public Material(string name)
            : base(name, new HashSet<char>() { '@', '/' })
        {
            _compositeMaterialType = CompositeMaterialType.None;
            _width = null;
            _properties = new List<MaterialProperty>();
        }


        // Methods                                                                                                                  
        [OnDeserialized]
        private void ReplaceLegacyProperties(StreamingContext context)
        {
            if (_properties == null) return;
            for (int i = 0; i < _properties.Count; i++)
            {
                if (_properties[i] is LegacyHyperelastic legacy) _properties[i] = legacy.Convert();
            }
        }
        public void AddProperty(MaterialProperty property)
        {
            if (IsElasticProperty(property))
            {
                foreach (MaterialProperty existingProperty in _properties)
                {
                    if (IsElasticProperty(existingProperty))
                        throw new CaeException("A material can contain only one elastic property.");
                }
            }
            if (property is Plastic && GetProperty<Hyperelastic>() != null ||
                property is Hyperelastic && GetProperty<Plastic>() != null)
                throw new CaeException(HyperelasticPlasticError);
            _properties.Add(property);
        }
        public const string HyperelasticPlasticError = "A hyperelastic material cannot contain a plastic property.";
        // A material that is not temperature dependent writes only the first row, so the temperatures of the other
        // rows, which the dialog keeps hidden, are not checked
        public void CheckTemperatures()
        {
            if (!_temperatureDependent) return;
            //
            foreach (MaterialProperty property in _properties)
            {
                if (property is Elastic elastic) elastic.CheckTemperatures();
                else if (property is Density density) density.CheckTemperatures();
                else if (property is ThermalExpansion thermalExpansion) thermalExpansion.CheckTemperatures();
                else if (property is ThermalConductivity thermalConductivity) thermalConductivity.CheckTemperatures();
                else if (property is SpecificHeat specificHeat) specificHeat.CheckTemperatures();
            }
        }
        public bool TryCheckTemperatures()
        {
            try
            {
                CheckTemperatures();
                return true;
            }
            catch (Exception) { return false; }
        }
        public static bool IsElasticProperty(MaterialProperty property)
        {
            return property is Elastic ||
                   property is ElasticEngineeringConstants ||
                   property is ElasticLamina ||
                   property is ElasticWithDensity ||
                   property is Hyperelastic ||
                   property is Hyperfoam;
        }
        public MaterialProperty GetProperty<T>()
        {
            foreach (MaterialProperty property in _properties)
            {
                if (property is T) return property;
            }
            return null;
        }
        public bool ContainsEquation()
        {
            foreach (var property in _properties)
            {
                if (property is Density den)
                {
                    for (int i = 0; i < den.DensityTemp.Length; i++)
                    {
                        // Check
                        if (den.DensityTemp[i][0].IsEquation()) return true;
                        if (den.DensityTemp[i][1].IsEquation()) return true;
                    }
                }
                else if (property is SlipWear sw)
                {
                    // Check
                    if (sw.Hardness.IsEquation()) return true;
                    if (sw.WearCoefficient.IsEquation()) return true;
                }
                else if (property is CompositeStrength cs)
                {
                    if (cs.TensileStrength1.IsEquation()) return true;
                    if (cs.CompressiveStrength1.IsEquation()) return true;
                    if (cs.TensileStrength2.IsEquation()) return true;
                    if (cs.CompressiveStrength2.IsEquation()) return true;
                    if (cs.ShearStrength12.IsEquation()) return true;
                    if (cs.ShearStrength23.IsEquation()) return true;
                    if (cs.TsaiWuCoefficient.IsEquation()) return true;
                }
                else if (property is Elastic el)
                {
                    for (int i = 0; i < el.YoungsPoissonsTemp.Length; i++)
                    {
                        // Check
                        if (el.YoungsPoissonsTemp[i][0].IsEquation()) return true;
                        if (el.YoungsPoissonsTemp[i][1].IsEquation()) return true;
                        if (el.YoungsPoissonsTemp[i][2].IsEquation()) return true;
                    }
                }
                else if (property is ElasticEngineeringConstants eec)
                {
                    for (int i = 0; i < eec.EngineeringConstantsTemp.Length; i++)
                    {
                        for (int j = 0; j < ElasticEngineeringConstants.NumberOfValues; j++)
                        {
                            if (eec.EngineeringConstantsTemp[i][j].IsEquation()) return true;
                        }
                    }
                }
                else if (property is ElasticLamina ela)
                {
                    for (int i = 0; i < ela.LaminaConstantsTemp.Length; i++)
                    {
                        for (int j = 0; j < ElasticLamina.NumberOfValues; j++)
                        {
                            if (ela.LaminaConstantsTemp[i][j].IsEquation()) return true;
                        }
                    }
                }
                else if (property is ElasticWithDensity ewd)
                {
                    // Check
                    if (ewd.YoungsModulus.IsEquation()) return true;
                    if (ewd.PoissonsRatio.IsEquation()) return true;
                    if (ewd.Density.IsEquation()) return true;
                }
                else if (property is Hyperelastic he)
                {
                    for (int i = 0; i < he.CoefficientsTemp.Length; i++)
                    {
                        for (int j = 0; j < he.CoefficientsTemp[i].Length; j++)
                        {
                            if (he.CoefficientsTemp[i][j].IsEquation()) return true;
                        }
                    }
                }
                else if (property is Hyperfoam hf)
                {
                    if (hf.ContainsEquation()) return true;
                }
                else if (property is Plastic pl)
                {
                    for (int i = 0; i < pl.StressStrainTemp.Length; i++)
                    {
                        // Check
                        if (pl.StressStrainTemp[i][0].IsEquation()) return true;
                        if (pl.StressStrainTemp[i][1].IsEquation()) return true;
                        if (pl.StressStrainTemp[i][2].IsEquation()) return true;
                    }
                }
                else if (property is ThermalExpansion te)
                {
                    for (int i = 0; i < te.ThermalExpansionTemp.Length; i++)
                    {
                        // Check
                        if (te.ThermalExpansionTemp[i][0].IsEquation()) return true;
                        if (te.ThermalExpansionTemp[i][1].IsEquation()) return true;
                    }
                }
                else if (property is ThermalConductivity tc)
                {
                    for (int i = 0; i < tc.ThermalConductivityTemp.Length; i++)
                    {
                        // Check
                        if (tc.ThermalConductivityTemp[i][0].IsEquation()) return true;
                        if (tc.ThermalConductivityTemp[i][1].IsEquation()) return true;
                    }
                }
                else if (property is SpecificHeat sh)
                {
                    for (int i = 0; i < sh.SpecificHeatTemp.Length; i++)
                    {
                        // Check
                        if (sh.SpecificHeatTemp[i][0].IsEquation()) return true;
                        if (sh.SpecificHeatTemp[i][1].IsEquation()) return true;
                    }
                }
                else throw new NotSupportedException();
            }
            return false;
        }
    }
}
