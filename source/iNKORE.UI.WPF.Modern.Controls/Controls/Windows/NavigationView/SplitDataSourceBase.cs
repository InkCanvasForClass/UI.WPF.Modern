// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace iNKORE.UI.WPF.Modern.Controls
{
    // The same copy of .Net Collections like C# ObservableCollection<string> data is splitted into multiple Vectors.
    // For example, the raw data is:  Homes Apps Music | Microsoft Development
    // raw Data SplitDataSource is splitted into 3 ObservableVector which is owned by SplitVector:
    //  A: Home 
    //  B: Apps Music Microsoft Development
    //  C: |
    // A flag vector is used to indicate which Vector the item belongs to and the flag vector is the same length with raw data.
    // so raw data: Homes Apps Music | Microsoft Development
    // flag vector:   A    B    B    C   B         B
    //  We never Add/Delete A,B and C Vector directly, but change the flag.
    //  If flag for Homes is changed from A to B, it asks A to remove it by indexInRawData first, then insert the new data to B vector with indexInRawData
    // SplitVector itself maintained the mapping between indexInRawData and indexInSplitVector.
    class SplitVector<T, SplitVectorID>
    {
        public SplitVector(SplitVectorID id, Func<T, int> indexOfFunction)
        {
            m_vectorID = id;
            m_indexFunctionFromDataSource = indexOfFunction;

            // TODO: WPF
            /*
            m_vector.set(winrt::make<Vector<T, MakeVectorParam<VectorFlag::Observable, VectorFlag::DependencyObjectBase>()>>(
                [this](const T& value)
                   {
                        return IndexOf(value);
                   }));
            */
            m_vector = new ObservableCollection<T>();
        }

        public SplitVectorID GetVectorIDForItem() { return m_vectorID; }

        public IList GetVector() { return m_vector; }

        public void OnRawDataRemove(int indexInOriginalVector, SplitVectorID vectorID)
        {
            if (Equals(m_vectorID, vectorID))
            {
                var index = IndexFromIndexInOriginalVector(indexInOriginalVector);
                if (index >= 0)
                {
                    m_vector.RemoveAt(index);
                    m_indexesInOriginalVector.RemoveAt(index);
                    m_positionsByOriginalIndex.Remove(indexInOriginalVector);
                }
            }

            int firstAffected = FindFirstOriginalIndexGreaterThan(indexInOriginalVector);
            if (firstAffected == m_indexesInOriginalVector.Count)
            {
                return;
            }

            // Only keys in the shifted suffix change. Keep the unaffected prefix intact
            // instead of clearing and rebuilding the complete dictionary.
            for (int i = firstAffected; i < m_indexesInOriginalVector.Count; i++)
            {
                int oldIndex = m_indexesInOriginalVector[i];
                m_positionsByOriginalIndex.Remove(oldIndex);
                int newIndex = oldIndex - 1;
                m_indexesInOriginalVector[i] = newIndex;
                m_positionsByOriginalIndex.Add(newIndex, i);
            }
        }

        public void OnRawDataInsert(int preferIndex, int indexInOriginalVector, T value, SplitVectorID vectorID)
        {
            // If this insertion is after every item in this split vector, no existing
            // original index or split position needs to move.
            if (m_indexesInOriginalVector.Count == 0 ||
                m_indexesInOriginalVector[m_indexesInOriginalVector.Count - 1] < indexInOriginalVector)
            {
                if (Equals(m_vectorID, vectorID))
                {
                    int splitIndex = m_indexesInOriginalVector.Count;
                    m_vector.Add(value);
                    m_indexesInOriginalVector.Add(indexInOriginalVector);
                    m_positionsByOriginalIndex.Add(indexInOriginalVector, splitIndex);
                }

                return;
            }

            // Existing items at the insertion index also move right, so include
            // the first equal raw index in the shifted suffix.
            int firstAffected = FindFirstOriginalIndexAtOrAfter(indexInOriginalVector);
            // Shift keys upward from the end so a new key cannot collide with an
            // old key that has not been removed yet.
            for (int i = m_indexesInOriginalVector.Count - 1; i >= firstAffected; i--)
            {
                int oldIndex = m_indexesInOriginalVector[i];
                m_positionsByOriginalIndex.Remove(oldIndex);
                int newIndex = oldIndex + 1;
                m_indexesInOriginalVector[i] = newIndex;
                m_positionsByOriginalIndex.Add(newIndex, i);
            }

            if (Equals(m_vectorID, vectorID))
            {
                m_vector.Insert(preferIndex, value);
                m_indexesInOriginalVector.Insert(preferIndex, indexInOriginalVector);
                m_positionsByOriginalIndex.Add(indexInOriginalVector, preferIndex);

                // The split positions of the inserted item's suffix move by one.
                for (int i = preferIndex + 1; i < m_indexesInOriginalVector.Count; i++)
                {
                    m_positionsByOriginalIndex[m_indexesInOriginalVector[i]] = i;
                }
            }
        }

        public void InsertAt(int preferIndex, int indexInOriginalVector, T value)
        {
            Debug.Assert(preferIndex >= 0);
            Debug.Assert(indexInOriginalVector >= 0);

            if (preferIndex == m_indexesInOriginalVector.Count)
            {
                // Initial population moves items in ascending raw-index order.
                m_vector.Add(value);
                m_indexesInOriginalVector.Add(indexInOriginalVector);
                m_positionsByOriginalIndex.Add(indexInOriginalVector, preferIndex);
                return;
            }

            m_vector.Insert(preferIndex, value);
            m_indexesInOriginalVector.Insert(preferIndex, indexInOriginalVector);
            m_positionsByOriginalIndex.Add(indexInOriginalVector, preferIndex);

            for (int i = preferIndex + 1; i < m_indexesInOriginalVector.Count; i++)
            {
                m_positionsByOriginalIndex[m_indexesInOriginalVector[i]] = i;
            }
        }

        public void Replace(int indexInOriginalVector, T value)
        {
            Debug.Assert(indexInOriginalVector >= 0);

            var index = IndexFromIndexInOriginalVector(indexInOriginalVector);
            var vector = m_vector;
            vector.RemoveAt(index);
            vector.Insert(index, value);
        }

        public void Clear()
        {
            m_vector.Clear();
            m_indexesInOriginalVector.Clear();
            m_positionsByOriginalIndex.Clear();
        }

        public void RemoveAt(int indexInOriginalVector)
        {
            Debug.Assert(indexInOriginalVector >= 0);
            var index = IndexFromIndexInOriginalVector(indexInOriginalVector);
            Debug.Assert(index >= 0 && index < m_indexesInOriginalVector.Count);
            m_vector.RemoveAt(index);
            m_indexesInOriginalVector.RemoveAt(index);
            m_positionsByOriginalIndex.Remove(indexInOriginalVector);

            for (int i = index; i < m_indexesInOriginalVector.Count; i++)
            {
                m_positionsByOriginalIndex[m_indexesInOriginalVector[i]] = i;
            }
        }

        public int IndexOf(T value)
        {
            int indexInOriginalVector = m_indexFunctionFromDataSource(value);
            return IndexFromIndexInOriginalVector(indexInOriginalVector);
        }

        public int IndexToIndexInOriginalVector(int index)
        {
            Debug.Assert(index >= 0 && index < Size());
            return m_indexesInOriginalVector[index];
        }

        public int IndexFromIndexInOriginalVector(int indexInOriginalVector)
        {
            return m_positionsByOriginalIndex.TryGetValue(indexInOriginalVector, out var position)
                ? position
                : -1;
        }

        private int FindFirstOriginalIndexGreaterThan(int originalIndex)
        {
            int low = 0;
            int high = m_indexesInOriginalVector.Count;
            while (low < high)
            {
                int middle = low + ((high - low) / 2);
                if (m_indexesInOriginalVector[middle] <= originalIndex)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }

        private int FindFirstOriginalIndexAtOrAfter(int originalIndex)
        {
            int low = 0;
            int high = m_indexesInOriginalVector.Count;
            while (low < high)
            {
                int middle = low + ((high - low) / 2);
                if (m_indexesInOriginalVector[middle] < originalIndex)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }

        int Size() { return m_indexesInOriginalVector.Count; }

        SplitVectorID m_vectorID;
        Collection<T> m_vector;
        List<int> m_indexesInOriginalVector = new List<int>();
        Dictionary<int, int> m_positionsByOriginalIndex = new Dictionary<int, int>();
        Func<T, int> m_indexFunctionFromDataSource;
    }

    class SplitDataSourceBase<T, SplitVectorID, AttachedDataType> where SplitVectorID : Enum
    {
        static readonly int SplitVectorSize = Enum.GetNames(typeof(SplitVectorID)).Length;

        public SplitVectorID GetVectorIDForItem(int index)
        {
            Debug.Assert(index >= 0 && index < RawDataSize());
            return m_flags[index];
        }

        public AttachedDataType AttachedData(int index)
        {
            Debug.Assert(index >= 0 && index < RawDataSize());
            return m_attachedData[index];
        }

        public void AttachedData(int index, AttachedDataType attachedData)
        {
            Debug.Assert(index >= 0 && index < RawDataSize());
            m_attachedData[index] = attachedData;
        }

        public void ResetAttachedData()
        {
            ResetAttachedData(DefaultAttachedData());
        }

        public void ResetAttachedData(AttachedDataType attachedData)
        {
            for (int i = 0; i < RawDataSize(); i++)
            {
                m_attachedData[i] = attachedData;
            }
        }

        public SplitVector<T, SplitVectorID> GetVectorForItem(int index)
        {
            if (index >= 0 && index < RawDataSize())
            {
                return m_splitVectors[Convert.ToInt32(m_flags[index])];
            }
            return null;
        }

        public void MoveItemsToVector(SplitVectorID newVectorID)
        {
            MoveItemsToVector(0, RawDataSize(), newVectorID);
        }

        public void MoveItemsToVector(int start, int end, SplitVectorID newVectorID)
        {
            Debug.Assert(start >= 0 && end <= RawDataSize());

            // Calculate the insertion point once instead of recounting the raw prefix
            // for every item in a bulk move.
            int preferredIndex = RangeCount(0, start, newVectorID);
            for (int i = start; i < end; i++)
            {
                if (Equals(m_flags[i], newVectorID))
                {
                    preferredIndex++;
                    continue;
                }

                MoveItemToVector(i, newVectorID, preferredIndex);
                preferredIndex++;
            }
        }

        public void MoveItemToVector(int index, SplitVectorID newVectorID)
        {
            Debug.Assert(index >= 0 && index < RawDataSize());
            MoveItemToVector(index, newVectorID, GetPreferIndex(index, newVectorID));
        }

        private void MoveItemToVector(int index, SplitVectorID newVectorID, int preferredIndex)
        {
            if (!Equals(m_flags[index], newVectorID))
            {
                var oldVectorID = m_flags[index];

                if (GetVectorForItem(index) is { } splitVector)
                {
                    splitVector.RemoveAt(index);
                }

                m_flags[index] = newVectorID;

                if (m_splitVectors[Convert.ToInt32(newVectorID)] is { } toVector)
                {
                    var value = GetAt(index);
                    toVector.InsertAt(preferredIndex, index, value);
                }

                OnItemMovedToVector(index, oldVectorID, newVectorID);
            }
        }

        protected virtual void OnItemMovedToVector(int index, SplitVectorID oldVectorID, SplitVectorID newVectorID)
        {
        }

        internal virtual int IndexOf(T value) => 0;
        internal virtual T GetAt(int index) => default;
        internal virtual int Size() => 0;
        internal virtual SplitVectorID DefaultVectorIDOnInsert() => default;
        internal virtual AttachedDataType DefaultAttachedData() => default;

        public int IndexOfImpl(T value, SplitVectorID vectorID)
        {
            int indexInOriginalVector = IndexOf(value);
            int index = -1;
            if (indexInOriginalVector != -1)
            {
                var vector = GetVectorForItem(indexInOriginalVector);
                if (vector != null && Equals(vector.GetVectorIDForItem(), vectorID))
                {
                    index = vector.IndexFromIndexInOriginalVector(indexInOriginalVector);
                }
            }
            return index;
        }

        public void InitializeSplitVectors(List<SplitVector<T, SplitVectorID>> vectors)
        {
            foreach (var vector in vectors)
            {
                m_splitVectors[Convert.ToInt32(vector.GetVectorIDForItem())] = vector;
            }
        }

        public SplitVector<T, SplitVectorID> GetVector(SplitVectorID vectorID)
        {
            return m_splitVectors[Convert.ToInt32(vectorID)];
        }


        public void OnClear()
        {
            // Clear all vectors
            foreach (var vector in m_splitVectors)
            {
                if (vector != null)
                {
                    vector.Clear();
                }
            }

            m_flags.Clear();
            m_attachedData.Clear();
        }

        public void OnRemoveAt(int startIndex, int count)
        {
            for (int i = startIndex + count - 1; i >= startIndex; i--)
            {
                OnRemoveAt(i);
            }
        }

        public void OnInsertAt(int startIndex, int count)
        {
            for (int i = startIndex; i < startIndex + count; i++)
            {
                OnInsertAt(i);
            }
        }

        public int RawDataSize()
        {
            return m_flags.Count;
        }

        public void SyncAndInitVectorFlagsWithID(SplitVectorID defaultID, AttachedDataType defaultAttachedData)
        {
            // Initialize the flags
            for (int i = 0; i < Size(); i++)
            {
                m_flags.Add(defaultID);
                m_attachedData.Add(defaultAttachedData);
            }
        }

        public void Clear()
        {
            OnClear();
        }

        void OnRemoveAt(int index)
        {
            var vectorID = m_flags[index];

            // Update mapping on all Vectors and Remove Item on vectorID vector;
            foreach (var vector in m_splitVectors)
            {
                if (vector != null)
                {
                    vector.OnRawDataRemove(index, vectorID);
                }
            }

            m_flags.RemoveAt(index);
            m_attachedData.RemoveAt(index);
        }

        void OnReplace(int index)
        {
            if (GetVectorForItem(index) is { } splitVector)
            {
                var value = GetAt(index);
                splitVector.Replace(index, value);
            }
        }

        void OnInsertAt(int index)
        {
            var vectorID = DefaultVectorIDOnInsert();
            var defaultAttachedData = DefaultAttachedData();
            var preferIndex = GetPreferIndex(index, vectorID);
            var data = GetAt(index);

            // Update mapping on all Vectors and Insert Item on vectorID vector;
            foreach (var vector in m_splitVectors)
            {
                if (vector != null)
                {
                    vector.OnRawDataInsert(preferIndex, index, data, vectorID);
                }
            }

            m_flags.Insert(index, vectorID);
            m_attachedData.Insert(index, defaultAttachedData);
        }

        int GetPreferIndex(int index, SplitVectorID vectorID)
        {
            return RangeCount(0, index, vectorID);
        }

        int RangeCount(int start, int end, SplitVectorID vectorID)
        {
            int count = 0;
            for (int i = start; i < end; i++)
            {
                if (Equals(m_flags[i], vectorID))
                {
                    count++;
                }
            }
            return count;
        }

        // length is the same as data source, and used to identify which SplitVector it belongs to.
        List<SplitVectorID> m_flags = new List<SplitVectorID>();
        List<AttachedDataType> m_attachedData = new List<AttachedDataType>();
        SplitVector<T, SplitVectorID>[] m_splitVectors = new SplitVector<T, SplitVectorID>[SplitVectorSize];
    }
}
