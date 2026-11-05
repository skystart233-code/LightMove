using System;

namespace grapher.Setup
{
    /// <summary>
    /// Normalizes the Win32 facility of an installer exit code without hiding
    /// the original value used for diagnostics.
    /// </summary>
    public static class InstallerExitCodes
    {
        public const int Success = 0;
        public const int RebootRequired = 3010;
        public const int AlreadyInstalled = 1638;
        public const int UserCancelled = 1602;
        public const int ElevationCancelled = 1223;

        public static int Normalize(int code)
        {
            uint value = unchecked((uint)code);
            if ((value & 0xFFFF0000U) == 0x80070000U)
                return (int)(value & 0x0000FFFFU);
            return code;
        }

        public static bool IsCancelled(int code)
        {
            int normalized = Normalize(code);
            return normalized == UserCancelled || normalized == ElevationCancelled;
        }

        public static bool IsAlreadyInstalled(int code)
        {
            return Normalize(code) == AlreadyInstalled;
        }

        public static string Format(int code)
        {
            uint value = unchecked((uint)code);
            return value > 0xFFFFU ? "0x" + value.ToString("X8") : code.ToString();
        }
    }
}
