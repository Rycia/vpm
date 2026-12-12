using System;
using UnityEngine;

namespace VF.Tests
{
    // Models VRCFury's managed-reference / GUID wrapper serialization without a VRCFury dependency.
    public sealed class ExporterFixture : MonoBehaviour
    {
        public UnityEngine.Object reference;
        [SerializeReference] public Feature feature;
        [Serializable] public sealed class Feature
        {
            [SerializeReference] public Feature next;
            public GuidReference wrapped;
        }
        [Serializable] public sealed class GuidReference { public string id; public UnityEngine.Object objRef; }
    }
}
