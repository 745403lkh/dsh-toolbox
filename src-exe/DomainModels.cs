namespace DshExternalTools
{
    /// <summary>One selectable profile bundle.</summary>
    public class BundleInfo
    {
        public string Name;
        public bool Enabled;
        public bool Installed;
        public bool Builtin;
        public bool Protected;
        public bool Official;
        public bool Self;
        public string Version;
        public string DisplayName;
        public string Description;
        public string PackagePath;
        public string DependencySpec;
        public string Author;
        public string License;
        public string Repository;
    }

    /// <summary>One diagnostic finding.</summary>
    public class DiagItem
    {
        internal ProfileBom BomRepair;
        public string Level;
        public string Title;
        public string Detail;
    }
}
