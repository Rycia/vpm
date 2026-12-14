namespace Rycia.Minitools
{
    internal static class MinitoolsMenu
    {
        internal const int SubmenuPriority = 980;

        // Windows treats a single ampersand as a menu access key.
#if UNITY_EDITOR_WIN
        internal const string MaterialMenu = "Rycia/Materials && Textures/";
#else
        internal const string MaterialMenu = "Rycia/Materials & Textures/";
#endif
    }
}
