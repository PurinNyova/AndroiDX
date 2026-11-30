// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.Backup members (listed in overrides.txt).
namespace AMDaemon
{
    public static partial class Backup
    {
        // shortcut: no backing store, so every boot reports the records broken and the game resets them to its
        // own defaults (zeroed records would mean "closes at 00:00"); persist records to files when operator settings matter.
        public static BackupRecordStatus GetRecordStatus(int recordIndex)
        {
            global::AMDaemonFake.Trace.Call("AMDaemon.Backup.GetRecordStatus");
            return BackupRecordStatus.BrokenData;
        }
    }
}
