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
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using CaeGlobals;
using CaeMesh;

namespace CaeModel
{
    [PmxType(3181)]
    public abstract class MaterialProperty : IContainsEquations
    {
        // Variables                                                                                                                
        [NonSerialized]
        protected const string _positive = "The value must be larger than 0.";


        // Properties                                                                                                               


        // Constructors                                                                                                             
        public MaterialProperty()
        {
        }
        public MaterialProperty(SerializationInfo info, StreamingContext context)
        {
        }


        // Methods                                                                                                                  
        protected double CheckPoissonsRatio(double value)
        {
            if (double.IsNaN(value) || value <= -1 || value >= 0.5)
                throw new CaeException("The Poisson's ratio must be larger than -1 and smaller than 0.5.");
            else return value;
        }
        // IContainsEquations
        public abstract void CheckEquations();
        public virtual bool TryCheckEquations()
        {
            try
            {
                CheckEquations();
                return true;
            }
            catch (Exception ex) { return false; }
        }
    }
}
