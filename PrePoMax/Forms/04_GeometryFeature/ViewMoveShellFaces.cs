// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using CaeGlobals;
using CaeMesh;
using DynamicTypeDescriptor;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PrePoMax.Forms
{
    public class ViewMoveShellFaces : UserControls.IMissingPropertyValues
    {
        // Variables
        private GeometrySelection _geometrySelection;
        private string _subPartName;
        private DynamicCustomTypeDescriptor _dctd;


        // Properties
        [CategoryAttribute("Data")]
        [OrderedDisplayName(0, 10, "Sub-part name")]
        [DescriptionAttribute("Select the sub-part the faces are moved to, or enter the name of a new one. The first " +
                              "sub-part of a part makes the part a compound of its sub-parts, so the faces left " +
                              "behind become a sub-part as well. Every sub-part is meshed into a mesh part of its " +
                              "own, which shares its nodes with the mesh parts beside it.")]
        [Id(1, 1)]
        public string SubPartName { get { return _subPartName; } set { _subPartName = value; } }
        //
        [CategoryAttribute("Region")]
        [OrderedDisplayName(0, 10, "Faces")]
        [DescriptionAttribute("Select the faces of one shell part to move. Hold the Shift key to select more than one " +
                              "face. A face belongs to one sub-part at a time, so it leaves the sub-part it was in.")]
        [Id(1, 2)]
        public string RegionSelection
        {
            get
            {
                int count = _geometrySelection.GeometryIds == null ? 0 : _geometrySelection.GeometryIds.Length;
                if (count <= 0) return "Empty";
                else if (count == 1) return "1 face";
                else return count + " faces";
            }
            set { }
        }



        // Constructors
        public ViewMoveShellFaces(GeometrySelection geometrySelection, string subPartName)
        {
            _geometrySelection = geometrySelection;
            _subPartName = subPartName;
            _dctd = ProviderInstaller.Install(this);
        }


        // Methods
        public GeometrySelection GetGeometrySelection()
        {
            return _geometrySelection;
        }
        public void PopulateDropDownList(string[] subPartNames, string newSubPartName)
        {
            CustomPropertyDescriptor property = _dctd.GetProperty(nameof(SubPartName));
            property.StatandardValues.Clear();
            foreach (string name in subPartNames) property.StatandardValues.Add(new StandardValueAttribute(name));
            property.StatandardValues.Add(new StandardValueAttribute(newSubPartName));
        }
        public bool IsPropertyValueMissing(string propertyName)
        {
            return propertyName == nameof(RegionSelection) &&
                   (_geometrySelection.GeometryIds == null || _geometrySelection.GeometryIds.Length == 0);
        }
    }
}
