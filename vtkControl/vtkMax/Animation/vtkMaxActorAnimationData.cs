// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using CaeGlobals;

namespace vtkControl
{
    // One animation frame of an actor: the coordinates of its points (null when they do not move), its values and
    // their extreme nodes
    public class vtkMaxActorAnimationData
    {
        // Variables
        private float[] _coordinates;
        private float[] _values;
        private vtkMaxExtreemeNode _minNode;
        private vtkMaxExtreemeNode _maxNode;
        private ResultFieldExchangeData _resultField;
        private ResultFieldExchangeData _blendedResultField;


        // Properties
        public float[] Coordinates { get { return _coordinates; } }
        public float[] Values { get { return _values; } }
        public vtkMaxExtreemeNode MinNode { get { return _minNode; } }
        public vtkMaxExtreemeNode MaxNode { get { return _maxNode; } }
        public ResultFieldExchangeData ResultField { get { return _resultField; } }


        // Constructors
        public vtkMaxActorAnimationData(NodesExchangeData nodes, NodesExchangeData extremeNodes)
        {
            _coordinates = GetCoordinates(nodes);
            _values = nodes?.Values;
            if (extremeNodes != null)
            {
                _minNode = new vtkMaxExtreemeNode(extremeNodes.Ids[0], extremeNodes.Coor[0], extremeNodes.Values[0]);
                _maxNode = new vtkMaxExtreemeNode(extremeNodes.Ids[1], extremeNodes.Coor[1], extremeNodes.Values[1]);
            }
            // Complete result components used by transformed actor copies
            _resultField = nodes?.ResultField;
        }
        private vtkMaxActorAnimationData()
        {
        }


        // Static methods
        // The frame between two frames, weighted toward the second; written into the arrays of the previous blended
        // frame when they fit. Its extreme nodes are the nearer frame's nodes with the blended extreme values
        public static vtkMaxActorAnimationData Blend(vtkMaxActorAnimationData first, vtkMaxActorAnimationData second,
                                                     float weight, vtkMaxActorAnimationData previous)
        {
            vtkMaxActorAnimationData blended = previous ?? new vtkMaxActorAnimationData();
            blended._coordinates = Blend(first._coordinates, second._coordinates, weight, blended._coordinates);
            blended._values = Blend(first._values, second._values, weight, blended._values);
            ResultFieldExchangeData resultField = Blend(first._resultField, second._resultField, weight,
                                                        blended._blendedResultField);
            if (resultField != first._resultField && resultField != second._resultField)
                blended._blendedResultField = resultField;
            blended._resultField = resultField;
            blended._minNode = Blend(first._minNode, second._minNode, weight);
            blended._maxNode = Blend(first._maxNode, second._maxNode, weight);
            return blended;
        }
        // Nodes with the same ids at two frames, weighted toward the second
        public static NodesExchangeData Blend(NodesExchangeData first, NodesExchangeData second, float weight)
        {
            if (first == null || second == null) return weight < 0.5f ? first : second;
            NodesExchangeData blended = new NodesExchangeData();
            blended.Ids = first.Ids;
            blended.FlatCoor = Blend(first.FlatCoor, second.FlatCoor, weight, null);
            blended.Values = Blend(first.Values, second.Values, weight, null);
            if (first.Coor != null && second.Coor != null && first.Coor.Length == second.Coor.Length)
            {
                blended.Coor = new double[first.Coor.Length][];
                for (int i = 0; i < first.Coor.Length; i++)
                {
                    double[] firstCoor = first.Coor[i];
                    double[] secondCoor = second.Coor[i];
                    if (firstCoor == null || secondCoor == null || firstCoor.Length != secondCoor.Length)
                    {
                        blended.Coor[i] = weight < 0.5f ? firstCoor : secondCoor;
                        continue;
                    }
                    double[] coor = new double[firstCoor.Length];
                    for (int j = 0; j < coor.Length; j++) coor[j] = (1 - weight) * firstCoor[j] + weight * secondCoor[j];
                    blended.Coor[i] = coor;
                }
            }
            else blended.Coor = weight < 0.5f ? first.Coor : second.Coor;
            return blended;
        }
        private static float[] Blend(float[] first, float[] second, float weight, float[] reused)
        {
            if (first == null && second == null) return null;
            float[] nearer = weight < 0.5f ? first ?? second : second ?? first;
            float[] blended = reused != null && reused.Length == nearer.Length ? reused : new float[nearer.Length];
            if (first == null || second == null || first.Length != second.Length)
            {
                Array.Copy(nearer, blended, nearer.Length);
                return blended;
            }
            float firstWeight = 1 - weight;
            for (int i = 0; i < blended.Length; i++) blended[i] = firstWeight * first[i] + weight * second[i];
            return blended;
        }
        private static ResultFieldExchangeData Blend(ResultFieldExchangeData first, ResultFieldExchangeData second,
                                                     float weight, ResultFieldExchangeData reused)
        {
            if (first == null || second == null) return weight < 0.5f ? first : second;
            if (first.Type != second.Type || first.ValueMode != second.ValueMode ||
                first.ComponentIndex != second.ComponentIndex || first.ScaleFactor != second.ScaleFactor)
                return weight < 0.5f ? first : second;
            //
            ResultFieldExchangeData blended = reused ?? new ResultFieldExchangeData();
            blended.Type = first.Type;
            blended.ValueMode = first.ValueMode;
            blended.ComponentIndex = first.ComponentIndex;
            blended.ScaleFactor = first.ScaleFactor;
            blended.ComponentValues = Blend(first.ComponentValues, second.ComponentValues, weight,
                                            blended.ComponentValues);
            blended.ImaginaryComponentValues = Blend(first.ImaginaryComponentValues, second.ImaginaryComponentValues,
                                                     weight, blended.ImaginaryComponentValues);
            return blended;
        }
        private static float[][] Blend(float[][] first, float[][] second, float weight, float[][] reused)
        {
            if (first == null || second == null || first.Length != second.Length) return null;
            float[][] blended = reused != null && reused.Length == first.Length ? reused : new float[first.Length][];
            for (int i = 0; i < first.Length; i++) blended[i] = Blend(first[i], second[i], weight, blended[i]);
            return blended;
        }
        private static vtkMaxExtreemeNode Blend(vtkMaxExtreemeNode first, vtkMaxExtreemeNode second, float weight)
        {
            if (first == null || second == null) return weight < 0.5f ? first : second;
            vtkMaxExtreemeNode nearer = weight < 0.5f ? first : second;
            double[] coordinates = nearer.Coor;
            if (first.Id == second.Id && first.Coor != null && second.Coor != null)
            {
                coordinates = new double[first.Coor.Length];
                for (int i = 0; i < coordinates.Length; i++)
                    coordinates[i] = (1 - weight) * first.Coor[i] + weight * second.Coor[i];
            }
            return new vtkMaxExtreemeNode(nearer.Id, coordinates, (1 - weight) * first.Value + weight * second.Value);
        }


        // Methods
        private static float[] GetCoordinates(NodesExchangeData nodes)
        {
            if (nodes == null) return null;
            if (nodes.FlatCoor != null) return nodes.FlatCoor;
            if (nodes.Coor == null) return null;
            //
            float[] coordinates = new float[3 * nodes.Coor.Length];
            for (int i = 0; i < nodes.Coor.Length; i++)
            {
                coordinates[3 * i] = (float)nodes.Coor[i][0];
                coordinates[3 * i + 1] = (float)nodes.Coor[i][1];
                coordinates[3 * i + 2] = (float)nodes.Coor[i][2];
            }
            return coordinates;
        }
        public double GetMemorySizeKb()
        {
            double bytes = 0;
            if (_coordinates != null) bytes += _coordinates.Length * sizeof(float);
            if (_values != null) bytes += _values.Length * sizeof(float);
            return bytes / 1024;
        }
    }
}
