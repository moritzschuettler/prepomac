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
using CaeModel;
using System;
using System.Collections.Generic;

namespace APIs.Python.Model
{
    // The behaviour shared by the region services. A region name is unique across all the mesh
    // entities, and every region is built from a selection in the model view.
    internal abstract class RegionService
    {
        // Variables
        private readonly ModelResolver _modelResolver;
        private readonly SelectionService _selectionService;
        private readonly IPythonModelGateway _modelGateway;


        // Properties
        protected ModelResolver ModelResolver { get { return _modelResolver; } }
        protected IPythonModelGateway ModelGateway { get { return _modelGateway; } }


        // Constructors
        protected RegionService(ModelResolver modelResolver, SelectionService selectionService,
                                IPythonModelGateway modelGateway)
        {
            _modelResolver = modelResolver;
            _selectionService = selectionService;
            _modelGateway = modelGateway;
        }


        // Methods
        protected FeMesh GetMeshOrNull()
        {
            return _modelResolver.GetModel().Mesh;
        }
        protected bool GetIsTwoDimensional()
        {
            ModelSpaceEnum modelSpace = _modelResolver.GetModel().Properties.ModelSpace;
            return modelSpace != ModelSpaceEnum.ThreeD && modelSpace != ModelSpaceEnum.Undefined;
        }
        protected SelectionCompilation CompileModelSelection(SelectionAPI selection, string target)
        {
            if (selection == null) throw new PythonAPIException("The argument 'selection' must not be None.");
            //
            return _selectionService.CompileForView(selection, "femodel", target);
        }
        // Only the characters a plain model item name takes, unless the region type accepts more
        protected virtual HashSet<char> GetAdditionalNameCharacters()
        {
            return null;
        }
        // A selection becomes a node set, an element set or a surface under a name of the application, so those
        // three refuse a name that starts as one
        protected virtual bool IsMadeFromSelection()
        {
            return true;
        }
        protected void ValidateNewName(string name, string allowedExistingName)
        {
            ValidateNewName(name, allowedExistingName, "name");
        }
        protected void ValidateNewName(string name, string allowedExistingName, string argumentName)
        {
            PythonNameComparer.ValidateFormat(name, argumentName, allowedExistingName, GetAdditionalNameCharacters());
            // A region an import or an older file named so keeps its name, but is given no other one of the kind
            if (IsMadeFromSelection() && !string.Equals(name, allowedExistingName, StringComparison.Ordinal))
            {
                string error = FeMesh.GetReservedNameError(name);
                if (error != null)
                    throw new PythonAPIException("The argument '" + argumentName + "' is not valid: " + error);
            }
            if (allowedExistingName != null && PythonNameComparer.AreSame(name, allowedExistingName)) return;
            // A region shares the name space with the other mesh entities
            foreach (string existingName in _modelResolver.GetAllMeshEntityNames())
            {
                if (PythonNameComparer.AreSame(name, existingName))
                    throw new PythonAPIException("The name '" + name + "' is already used by another model item.");
            }
        }
        // An internal region is the converted selection of the item that made it, and the model tree does not
        // show it, so it changes only through that item
        protected static void RefuseInternal(NamedClass region, string regionDescription, string action)
        {
            if (region == null || !region.Internal) return;
            //
            throw new PythonAPIException("The " + regionDescription + " '" + region.Name + "' is internal: it " +
                                         "belongs to the model item that made it from a selection, so it cannot " +
                                         "be " + action + ". Change the region of that item instead.");
        }
        protected static void RefuseInternalArgument(NamedClass region, string regionDescription, string argumentName)
        {
            if (region == null || !region.Internal) return;
            //
            throw new PythonAPIException("The argument '" + argumentName + "' names the " + regionDescription + " '" +
                                         region.Name + "', which is internal: it belongs to the model item that " +
                                         "made it from a selection, and the dialog does not offer it. Give a " +
                                         regionDescription + " the model tree shows.");
        }
        protected void EnsureCommandsAvailable()
        {
            if (_modelGateway == null)
                throw new PythonAPIException("Model changes are not available in this Python API context.");
        }
    }
}
