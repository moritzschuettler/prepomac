// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using CaeModel;
using System.Collections.Generic;

namespace APIs.Python.Model
{
    public class MaterialsAPI : ModelItemsAPI<Material, MaterialAPI>
    {
        // Variables
        private readonly MaterialService _service;


        // Constructors
        internal MaterialsAPI(MaterialService service)
            : base("material")
        {
            _service = service;
        }


        // Methods
        [PythonAPI("Adds a material using command history. The properties are created by pmx.create. " +
                   "Set temperature_dependent to write the temperature column and every property row. A " +
                   "material that is not temperature dependent writes only the first row of every property " +
                   "but plastic and no temperature, so a property other than plastic with more than one row " +
                   "or a non-zero temperature is refused, naming temperature_dependent. A second elastic " +
                   "property is refused, and so is a density together with elastic_with_density, which holds " +
                   "the density.",
                   Arguments = "name: str, properties: MaterialProperty or list[MaterialProperty], " +
                               "description: str = None, temperature_dependent: bool = False",
                   Returns = "Material",
                   Example = "pmx.model.materials.add('Steel', [pmx.create.elastic(210000, 0.3)])")]
        public MaterialAPI add(object name, object properties, object description = null,
                               object temperature_dependent = null)
        {
            string nameText = PythonValueConverter.ToText(name, "name", false);
            string descriptionText = PythonValueConverter.ToText(description, "description", true);
            _service.Add(nameText, properties, descriptionText, temperature_dependent);
            return this[nameText];
        }

        [PythonAPI("Replaces an existing material using command history. A value that is not given keeps " +
                   "the value the material already carries. When properties or temperature_dependent is " +
                   "given, the merged material is checked the way add checks it.",
                   Arguments = "old_name: str, name: str = None, properties: MaterialProperty or " +
                               "list[MaterialProperty] = None, description: str = None, " +
                               "temperature_dependent: bool = None", Returns = "Material")]
        public MaterialAPI replace(object old_name, object name = null, object properties = null,
                                   object description = null, object temperature_dependent = null)
        {
            string oldName = PythonValueConverter.ToText(old_name, "old_name", false);
            string nameText = PythonValueConverter.ToText(name, "name", true);
            string descriptionText = PythonValueConverter.ToText(description, "description", true);
            Material material = _service.Replace(oldName, nameText, properties, descriptionText,
                                                  temperature_dependent);
            return this[material.Name];
        }
        //
        [PythonAPI("Sets the complete material list in order as one command. A name retains the material and its " +
                   "keyword edits. A dictionary creates a fresh material, even under an existing name. It takes " +
                   "the arguments of add and optionally active (default True). Omitted materials are removed.",
                   Arguments = "materials: list[str or dict]", Returns = "None",
                   Example = "pmx.model.materials.set_all(['Steel', dict(name='Copper', properties=pmx.create.density(8.96e-9))])")]
        public void set_all(object materials)
        {
            _service.SetAll(materials);
        }
        //
        // The characters Material adds to the ones every name may contain
        protected override HashSet<char> GetAdditionalNameCharacters()
        {
            return new HashSet<char>() { '@' };
        }
        protected override string[] GetItemNames()
        {
            return _service.GetNames();
        }
        protected override Material GetItem(string name)
        {
            return _service.GetMaterial(name);
        }
        protected override MaterialAPI CreateItemAPI(string name)
        {
            return new MaterialAPI(name, _service);
        }
        protected override void DuplicateItems(string[] names)
        {
            _service.Duplicate(names);
        }
        protected override void SetItemsActive(Material[] items, bool active)
        {
            _service.SetActive(items, active);
        }
        protected override void RemoveItems(string[] names)
        {
            _service.Remove(names);
        }
        protected override void RenameItem(Material item, string newName)
        {
            _service.Rename(item, newName);
        }
        public override string ToString()
        {
            string[] names = GetItemNames();
            return "Materials(count=" + names.Length + ", names=" + new StringListAPI(names).ToString() + ")";
        }
    }
}
