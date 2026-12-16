// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Xaml;
using iNKORE.UI.WPF.Modern.Common;

namespace iNKORE.UI.WPF.Modern.Controls
{
    public class RecyclePool
    {
        public void PutElement(
            UIElement element,
            string key)
        {
            PutElementCore(element, key, null /* owner */);
        }

        public void PutElement(
            UIElement element,
            string key,
            UIElement owner)
        {
            PutElementCore(element, key, owner);
        }

        public UIElement TryGetElement(
            string key)
        {
            return TryGetElementCore(key, null /* owner */);
        }

        public UIElement TryGetElement(
            string key,
            UIElement owner)
        {
            return TryGetElementCore(key, owner);
        }

        protected virtual void PutElementCore(
            UIElement element,
            string key,
            UIElement owner)
        {
            var winrtKey = key;
            var winrtOwner = owner;
            var winrtOwnerAsPanel = EnsureOwnerIsPanelOrNull(winrtOwner);

            if (!m_elements.TryGetValue(winrtKey, out var bucket))
            {
                bucket = new PoolBucket();
                m_elements.Add(winrtKey, bucket);
            }

            var elementInfo = new ElementInfo(element, winrtOwnerAsPanel, ++m_nextSequence);
            elementInfo.GlobalNode = bucket.Elements.AddLast(elementInfo);

            if (winrtOwnerAsPanel == null)
            {
                elementInfo.OwnerNode = bucket.OwnerlessElements.AddLast(elementInfo);
            }
            else
            {
                if (!bucket.ElementsByOwner.TryGetValue(winrtOwnerAsPanel, out var ownerElements))
                {
                    ownerElements = new LinkedList<ElementInfo>();
                    bucket.ElementsByOwner.Add(winrtOwnerAsPanel, ownerElements);
                }

                elementInfo.OwnerNode = ownerElements.AddLast(elementInfo);
            }
        }

        protected virtual UIElement TryGetElementCore(
            string key,
            UIElement owner)
        {
            if (m_elements.TryGetValue(key, out var bucket) && bucket.Elements.Count > 0)
            {
                var ownerAsPanel = EnsureOwnerIsPanelOrNull(owner);

                LinkedListNode<ElementInfo> sameOwnerNode = null;
                if (ownerAsPanel != null)
                {
                    if (bucket.ElementsByOwner.TryGetValue(ownerAsPanel, out var ownerElements))
                    {
                        sameOwnerNode = ownerElements.First;
                    }
                }
                else
                {
                    sameOwnerNode = bucket.OwnerlessElements.First;
                }

                var ownerlessNode = ownerAsPanel == null ? null : bucket.OwnerlessElements.First;
                ElementInfo elementInfo;

                // The previous List.FindIndex selected the earliest item matching either the
                // requested owner or the ownerless bucket. Sequence preserves that exact order.
                if (sameOwnerNode != null && ownerlessNode != null)
                {
                    elementInfo = sameOwnerNode.Value.Sequence <= ownerlessNode.Value.Sequence
                        ? sameOwnerNode.Value
                        : ownerlessNode.Value;
                }
                else if (sameOwnerNode != null)
                {
                    elementInfo = sameOwnerNode.Value;
                }
                else if (ownerlessNode != null)
                {
                    elementInfo = ownerlessNode.Value;
                }
                else
                {
                    // Preserve the original fallback to the most recently pooled element.
                    elementInfo = bucket.Elements.Last.Value;
                }

                bucket.Elements.Remove(elementInfo.GlobalNode);
                if (elementInfo.Owner == null)
                {
                    bucket.OwnerlessElements.Remove(elementInfo.OwnerNode);
                }
                else
                {
                    var ownerElements = bucket.ElementsByOwner[elementInfo.Owner];
                    ownerElements.Remove(elementInfo.OwnerNode);
                    if (ownerElements.Count == 0)
                    {
                        bucket.ElementsByOwner.Remove(elementInfo.Owner);
                    }
                }

                if (bucket.Elements.Count == 0)
                {
                    m_elements.Remove(key);
                }

                if (elementInfo.Owner != null && elementInfo.Owner != ownerAsPanel)
                {
                    // Element is still under its parent. remove it from its parent.
                    var panel = elementInfo.Owner;
                    int childIndex = panel.Children.IndexOf(elementInfo.Element);
                    if (childIndex < 0)
                    {
                        throw new Exception("ItemsRepeater's child not found in its Children collection.");
                    }

                    panel.Children.RemoveAt(childIndex);
                }

                return elementInfo.Element;
            }

            return null;
        }

        #region Properties

        internal static readonly DependencyProperty ReuseKeyProperty =
            DependencyProperty.RegisterAttached(
                "ReuseKey",
                typeof(string),
                typeof(RecyclePool),
                new PropertyMetadata(string.Empty));

        internal static string GetReuseKey(UIElement element)
        {
            return (string)element.GetValue(ReuseKeyProperty);
        }

        internal static void SetReuseKey(UIElement element, string value)
        {
            element.SetValue(ReuseKeyProperty, value);
        }

        private static readonly AttachableMemberIdentifier PoolInstanceProperty =
            new AttachableMemberIdentifier(
                typeof(RecyclePool),
                "PoolInstance");

        public static RecyclePool GetPoolInstance(DataTemplate dataTemplate)
        {
            AttachablePropertyServices.TryGetProperty<RecyclePool>(dataTemplate, PoolInstanceProperty, out var value);
            return value;
        }

        public static void SetPoolInstance(DataTemplate dataTemplate, RecyclePool value)
        {
            AttachablePropertyServices.SetProperty(dataTemplate, PoolInstanceProperty, value);
        }

        internal static readonly DependencyProperty OriginTemplateProperty =
            DependencyProperty.RegisterAttached(
                "OriginTemplate",
                typeof(DataTemplate),
                typeof(RecyclePool),
                null);

        #endregion

        private Panel EnsureOwnerIsPanelOrNull(UIElement owner)
        {
            Panel ownerAsPanel = null;
            if (owner != null)
            {
                ownerAsPanel = owner as Panel;
                if (ownerAsPanel == null)
                {
                    throw new ArgumentException("owner must to be a Panel or null.");
                }
            }

            return ownerAsPanel;
        }

        private sealed class PoolBucket
        {
            public LinkedList<ElementInfo> Elements { get; } = new LinkedList<ElementInfo>();
            public LinkedList<ElementInfo> OwnerlessElements { get; } = new LinkedList<ElementInfo>();
            public Dictionary<Panel, LinkedList<ElementInfo>> ElementsByOwner { get; } =
                new Dictionary<Panel, LinkedList<ElementInfo>>();
        }

        private class ElementInfo
        {
            public ElementInfo(UIElement element, Panel owner, long sequence)
            {
                Element = element;
                Owner = owner;
                Sequence = sequence;
            }

            public UIElement Element { get; }
            public Panel Owner { get; }
            public long Sequence { get; }
            public LinkedListNode<ElementInfo> GlobalNode { get; set; }
            public LinkedListNode<ElementInfo> OwnerNode { get; set; }
        }

        private readonly Dictionary<string, PoolBucket> m_elements = new Dictionary<string, PoolBucket>();
        private long m_nextSequence;
    }
}
