// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.ComponentModel;
using System.Globalization;
using UnitsNet;
using UnitsNet.Units;

namespace CaeGlobals
{
    public class StringCompressibilityConverter : TypeConverter
    {
        // Variables                                                                                                                
        protected static PressureUnit _pressureUnit = PressureUnit.Pascal;
        protected static string inverseSuperscript = "⁻¹";
        protected static string[] inverseSuffixes = new string[] { inverseSuperscript, "^-1", "-1" };
        protected static string error = "Unable to parse quantity. Expected the form \"{value} {pressure unit " +
                                        "abbreviation}" + inverseSuperscript + "\", \"{value} {pressure unit " +
                                        "abbreviation}^-1\" or \"{value} 1/{pressure unit abbreviation}\", such as " +
                                        "\"0.001 MPa" + inverseSuperscript + "\".";


        // Properties                                                                                                               
        public static string SetUnit
        {
            set
            {
                if (value == "") _pressureUnit = (PressureUnit)MyUnit.NoUnit;
                else _pressureUnit = Pressure.ParseUnit(value);
            }
        }
        public static string GetUnitAbbreviation(PressureUnit pressureUnit)
        {
            if ((int)pressureUnit == MyUnit.NoUnit) return "";
            else return Pressure.GetAbbreviation(pressureUnit) + inverseSuperscript;
        }


        // Constructors                                                                                                             
        public StringCompressibilityConverter()
        {
        }


        // Methods                                                                                                                  
        public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
        {
            if (sourceType == typeof(string)) return true;
            else return base.CanConvertFrom(context, sourceType);
        }
        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            // Convert from string
            if (value is string valueString) return MyNCalc.ConvertFromString(valueString, ConvertToCurrentUnits);
            else return base.ConvertFrom(context, culture, value);
        }
        public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
        {
            // Convert to string
            try
            {
                if (destinationType == typeof(string))
                {
                    if (value is double valueDouble)
                    {
                        string valueString = valueDouble.ToString();
                        string unit = GetUnitAbbreviation(_pressureUnit);
                        if (unit.Length > 0) valueString += " " + unit;
                        return valueString;
                    }
                }
                return base.ConvertTo(context, culture, value, destinationType);
            }
            catch
            {
                return base.ConvertTo(context, culture, value, destinationType);
            }
        }
        //
        public static double ConvertToCurrentUnits(string valueWithUnitString)
        {
            try
            {
                valueWithUnitString = valueWithUnitString.Trim();
                string valueString;
                string unitString;
                int slashId = valueWithUnitString.LastIndexOf('/');
                if (slashId >= 0)
                {
                    valueString = valueWithUnitString.Substring(0, slashId).Trim();
                    unitString = valueWithUnitString.Substring(slashId + 1).Trim();
                    string[] valueParts = valueString.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (valueParts.Length == 2 && valueParts[1] == "1") valueString = valueParts[0];
                    else if (valueParts.Length != 1) throw new FormatException(error);
                }
                else
                {
                    string inverseSuffix = Array.Find(inverseSuffixes, suffix => valueWithUnitString.EndsWith(suffix));
                    if (inverseSuffix == null) throw new FormatException(error);
                    //
                    string valueAndUnit = valueWithUnitString.Substring(0, valueWithUnitString.Length -
                                                                           inverseSuffix.Length).Trim();
                    int spaceId = valueAndUnit.LastIndexOf(' ');
                    if (spaceId < 0) throw new FormatException(error);
                    //
                    valueString = valueAndUnit.Substring(0, spaceId).Trim();
                    unitString = valueAndUnit.Substring(spaceId + 1).Trim();
                }
                //
                double baseValue;
                if (!double.TryParse(valueString, out baseValue)) throw new FormatException(error);
                if ((int)_pressureUnit == MyUnit.NoUnit) return baseValue;
                //
                PressureUnit pressureUnit = Pressure.ParseUnit(unitString);
                Pressure pressure = Pressure.From(1, pressureUnit).ToUnit(_pressureUnit);
                //
                return baseValue / pressure.Value;
            }
            catch (Exception ex)
            {
                throw new Exception(ex.Message + Environment.NewLine + Environment.NewLine + SupportedUnitAbbreviations());
            }
        }
        public static string SupportedUnitAbbreviations()
        {
            return StringPressureConverter.SupportedUnitAbbreviations();
        }
    }
}
