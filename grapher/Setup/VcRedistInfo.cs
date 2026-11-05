// Fixed Microsoft build input. Keep these values identical to
// packaging/vc-redist.json; scripts/build.ps1 rejects a mismatch.
namespace grapher.Setup
{
    public static class VcRedistInfo
    {
        public const string FileName = "VC_redist.x64.exe";
        public const long Size = 25635768L;
        public const string Sha256 = "cc0ff0eb1dc3f5188ae6300faef32bf5beeba4bdd6e8e445a9184072096b713b";
        public const string Version = "14.44.35211.0";
        public const string Url = "https://download.visualstudio.microsoft.com/download/pr/990c720a-46ce-4dc7-87b9-c2eb615d34b9/CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B/VC_redist.x64.exe";

        public static System.Version MinimumVersion
        {
            get { return new System.Version(14, 44, 35211, 0); }
        }
    }

    public static class OfficialPackageHashes
    {
        public const string DriverSha256 = "8A62C4DEEF2774B43A7363B352EDA79897533A1080C9C26FFEFF0559E43358D7";
        public const string InstallerSha256 = "B3B4948DE9470A5727390ED016507B59D2C628463E42AAF1B75E906EE04F58A9";
        public const string DriverRelativePath = "driver\\rawaccel.sys";
        public const string InstallerFileName = "installer.exe";
    }
}
