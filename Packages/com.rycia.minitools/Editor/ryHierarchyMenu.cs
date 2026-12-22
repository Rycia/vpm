using UnityEditor;

namespace Rycia.Minitools
{
    internal static class HierarchyMenu
    {
        // The Hierarchy omits invalid GameObject commands. Target only the
        // individual commands so other items in their submenus stay available.
        [MenuItem("GameObject/UI Toolkit/UI Document", true)]
        [MenuItem("GameObject/XR/Convert Main Camera To XR Rig", true)]
        [MenuItem("GameObject/Demigiant/DOTween Manager", true)]
        private static bool ShowInHierarchy() => false;
    }
}
