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
using System.ComponentModel;
using CaeGlobals;
using DynamicTypeDescriptor;

namespace PrePoMax
{
    [PmxType(10520)]
    public class ViewMasterSlaveMultiRegion : UserControls.IMissingPropertyValues
    {
        // Variables                                                                                                                
        [PmxKey(0)] private IMasterSlaveMultiRegion _region;
        [PmxKey(1)] private Dictionary<RegionTypeEnum, string> _masterRegionTypePropertyNamePairs;
        [PmxKey(2)] private Dictionary<string, RegionTypeEnum> _masterRegionNameRegionTypePairs;
        [PmxKey(3)] private Dictionary<RegionTypeEnum, string> _slaveRegionTypePropertyNamePairs;
        [PmxKey(4)] private Dictionary<string, RegionTypeEnum> _slaveRegionNameRegionTypePairs;
        [PmxKey(5)] private DynamicCustomTypeDescriptor _dctd = null;


        // Properties                                                                                                               
        [Browsable(false)]
        public virtual string MasterRegionType
        {
            // This function returns strings because using enum RegionType shows all items in the drop down box
            get
            {
                if (_region == null) return "";
                if (_masterRegionTypePropertyNamePairs.ContainsKey(_region.MasterRegionType))
                    return _region.MasterRegionType.ToFriendlyString();
                else throw new NotSupportedException();
            }
            set
            {
                _region.MasterRegionType =_masterRegionNameRegionTypePairs[value];
                CustomPropertyDescriptor cpd;
                cpd = _dctd.GetProperty(_masterRegionTypePropertyNamePairs[_region.MasterRegionType]);
                _region.MasterRegionName = cpd.StatandardValues.First().ToString();
                //
                UpdateRegionVisibility();
            }
        }
        //
        [Browsable(false)]
        public virtual string SlaveRegionType
        {
            // This function returns strings because using enum RegionType shows all items in the drop down box
            get
            {
                if (_region == null || _region.SlaveRegionType == RegionTypeEnum.None) return "";
                else if (_slaveRegionTypePropertyNamePairs.ContainsKey(_region.SlaveRegionType))
                    return _region.SlaveRegionType.ToFriendlyString();
                else throw new NotSupportedException();
            }
            set
            {
                _region.SlaveRegionType = _slaveRegionNameRegionTypePairs[value];
                CustomPropertyDescriptor cpd;
                cpd = _dctd.GetProperty(_slaveRegionTypePropertyNamePairs[_region.SlaveRegionType]);
                _region.SlaveRegionName = cpd.StatandardValues.First().ToString();
                //
                UpdateRegionVisibility();
            }
        }
        //
        [Browsable(false)]
        public DynamicCustomTypeDescriptor DynamicCustomTypeDescriptor { get { return _dctd; } set { _dctd = value; } }


        // Constructors                                                                                                             
        public ViewMasterSlaveMultiRegion()
        {
        }


        // Methods                                                                                                                  
        public void SetBase(IMasterSlaveMultiRegion region, Dictionary<RegionTypeEnum, string> masterRegionTypePropertyNamePairs,
                            Dictionary<RegionTypeEnum, string> slaveRegionTypePropertyNamePairs)
        {
            _region = region;
            _masterRegionTypePropertyNamePairs = masterRegionTypePropertyNamePairs;
            _slaveRegionTypePropertyNamePairs = slaveRegionTypePropertyNamePairs;
            //
            _masterRegionNameRegionTypePairs = new Dictionary<string, RegionTypeEnum>();
            if (_masterRegionTypePropertyNamePairs != null)
            {
                foreach (var entry in _masterRegionTypePropertyNamePairs)
                    _masterRegionNameRegionTypePairs.Add(entry.Key.ToFriendlyString(), entry.Key);
            }
            //
            _slaveRegionNameRegionTypePairs = new Dictionary<string, RegionTypeEnum>();
            if (_slaveRegionTypePropertyNamePairs != null)
            {
                foreach (var entry in _slaveRegionTypePropertyNamePairs)
                    _slaveRegionNameRegionTypePairs.Add(entry.Key.ToFriendlyString(), entry.Key);
            }
        }
        public void PopulateDropDownLists(Dictionary<RegionTypeEnum, string[]> masterRegionTypeListItemsPairs,
                                            Dictionary<RegionTypeEnum, string[]> slaveRegionTypeListItemsPairs)
        {
            // Master
            if (masterRegionTypeListItemsPairs != null)
            {
                foreach (var entry in masterRegionTypeListItemsPairs)
                    _dctd.PopulateProperty(_masterRegionTypePropertyNamePairs[entry.Key], entry.Value);
            }
            // Slave
            if (slaveRegionTypeListItemsPairs != null)
            {
                foreach (var entry in slaveRegionTypeListItemsPairs)
                    _dctd.PopulateProperty(_slaveRegionTypePropertyNamePairs[entry.Key], entry.Value);
            }
            // Prepare the region drop down list
            PopulateDropDownListForRegionType(masterRegionTypeListItemsPairs, slaveRegionTypeListItemsPairs);
            // Update visible dorp down lists
            UpdateRegionVisibility();
        }
        private void PopulateDropDownListForRegionType(Dictionary<RegionTypeEnum, string[]> masterRegionTypeListItemsPairs,
                                                       Dictionary<RegionTypeEnum, string[]> slaveRegionTypeListItemsPairs)
        {
            // Master
            List<string> types = new List<string>();
            bool selection = false;
            foreach (var entry in masterRegionTypeListItemsPairs)
            {
                if (entry.Value.Length > 0) types.Add(entry.Key.ToFriendlyString());
                if (entry.Key == RegionTypeEnum.Selection) selection = true;
            }
            //
            int numOfItemsToBeBrowsable = 2;
            if (selection) numOfItemsToBeBrowsable = 1;
            _dctd.PopulateProperty(() => this.MasterRegionType, types.ToArray(), false, numOfItemsToBeBrowsable);
            // Slave
            if (slaveRegionTypeListItemsPairs != null)
            {
                types = new List<string>();
                selection = false;
                foreach (var entry in slaveRegionTypeListItemsPairs)
                {
                    if (entry.Value.Length > 0) types.Add(entry.Key.ToFriendlyString());
                    if (entry.Key == RegionTypeEnum.Selection) selection = true;
                }
                //
                numOfItemsToBeBrowsable = 2;
                if (selection) numOfItemsToBeBrowsable = 1;
                _dctd.PopulateProperty(() => this.SlaveRegionType, types.ToArray(), false, numOfItemsToBeBrowsable);
            }
        }
        public virtual void UpdateRegionVisibility()
        {
            bool browsable;
            // Master
            foreach (var entry in _masterRegionTypePropertyNamePairs)
            {
                browsable = _region.MasterRegionType == entry.Key;
                _dctd.GetProperty(entry.Value).SetIsBrowsable(browsable);
            }
            // Slave
            if (_slaveRegionTypePropertyNamePairs != null)
            {
                foreach (var entry in _slaveRegionTypePropertyNamePairs)
                {
                    browsable = _region.SlaveRegionType == entry.Key;
                    _dctd.GetProperty(entry.Value).SetIsBrowsable(browsable);
                }
            }
        }
        public bool IsMasterRegionTypeAvailable(RegionTypeEnum regionType)
        {
            string regionTypeName = regionType.ToFriendlyString();
            return _dctd.GetProperty(nameof(MasterRegionType)).StatandardValues
                   .Any(value => value.ToString() == regionTypeName);
        }
        public bool IsMasterRegionPickedInView()
        {
            if (_region == null) return false;
            return _region.MasterRegionType == RegionTypeEnum.Selection ||
                   (_region.MasterRegionType == RegionTypeEnum.ReferencePointName &&
                    IsMasterRegionTypeAvailable(RegionTypeEnum.Selection));
        }
        public bool SetMasterRegionToPickedReferencePoint(string referencePointName)
        {
            if (_region == null) return false;
            if (_region.MasterRegionType != RegionTypeEnum.ReferencePointName)
            {
                if (_region.MasterRegionType != RegionTypeEnum.Selection ||
                    !IsMasterRegionTypeAvailable(RegionTypeEnum.ReferencePointName)) return false;
                MasterRegionType = RegionTypeEnum.ReferencePointName.ToFriendlyString();
            }
            _region.MasterRegionName = referencePointName;
            return true;
        }
        public bool SetMasterRegionToPickedSelection(int[] ids)
        {
            if (_region == null || ids == null || ids.Length == 0) return false;
            if (_region.MasterRegionType != RegionTypeEnum.ReferencePointName ||
                !IsMasterRegionTypeAvailable(RegionTypeEnum.Selection)) return false;
            MasterRegionType = RegionTypeEnum.Selection.ToFriendlyString();
            return true;
        }
        public virtual bool IsPropertyValueMissing(string propertyName)
        {
            if (_region == null) return false;
            else if (propertyName == nameof(MasterRegionType))
                return IsSelectionEmpty(_region.MasterRegionType, _region.MasterCreationIds);
            else if (propertyName == nameof(SlaveRegionType))
                return IsSelectionEmpty(_region.SlaveRegionType, _region.SlaveCreationIds);
            else return false;
        }
        protected static bool IsSelectionEmpty(RegionTypeEnum regionType, int[] creationIds)
        {
            return regionType == RegionTypeEnum.Selection && (creationIds == null || creationIds.Length == 0);
        }
    }
}
