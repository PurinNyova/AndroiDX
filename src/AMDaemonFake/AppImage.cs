// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.AppImage members (listed in overrides.txt).
namespace AMDaemon
{
    public static partial class AppImage
    {
        // On cabinets amdaemon mounts option images here; segatools maps it to "<Package>/options" (option=options).
        // The port runtime sets the working directory to the game root before the game asks.
        public static global::System.String OptionMountRootPath
        {
            get
            {
                global::AMDaemonFake.Trace.Call("AMDaemon.AppImage.OptionMountRootPath");
                return global::System.IO.Path.Combine(global::System.IO.Directory.GetCurrentDirectory(), "options").Replace('\\', '/');
            }
        }
    }
}
