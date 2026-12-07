using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

namespace LightTools
{
    internal sealed class WorkerBudget : IDisposable
    {
        internal const uint MemoryMiB = 256;
        private IntPtr job;
        [StructLayout(LayoutKind.Sequential)] private struct Basic { internal long ProcessTime, JobTime; internal uint Flags; internal UIntPtr Minimum, Maximum; internal uint Active; internal UIntPtr Affinity; internal uint Priority, Scheduling; }
        [StructLayout(LayoutKind.Sequential)] private struct Counters { internal ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
        [StructLayout(LayoutKind.Sequential)] private struct Limits { internal Basic Basic; internal Counters IO; internal UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr handle, int type, ref Limits limits, uint length);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr handle, IntPtr process);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        internal WorkerBudget()
        {
            job = CreateJobObject(IntPtr.Zero, null);
            Limits limits = new Limits { Basic = new Basic { Flags = 0x2000 | 0x100 | 8, Active = 1 }, ProcessMemory = new UIntPtr(MemoryMiB * 1024 * 1024) };
            if (job == IntPtr.Zero || !SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf(typeof(Limits)))) { Dispose(); throw new InvalidOperationException("无法启用转换资源限制，本次转换未开始。"); }
        }
        internal void Attach(Process process) { if (!AssignProcessToJobObject(job, process.Handle)) throw new InvalidOperationException("无法隔离转换进程，本次转换未开始。"); }
        public void Dispose() { if (job != IntPtr.Zero) { CloseHandle(job); job = IntPtr.Zero; } }
    }
    internal static class ConversionWorker
    {
        private static int active;
        internal static int ActiveCount { get { return Thread.VolatileRead(ref active); } }
        public sealed class Request { public string Source { get; set; } public string Staged { get; set; } public string Report { get; set; } public PictureFormat Format { get; set; } }
        internal static int Run(string[] args)
        {
            Request request = null;
            try
            {
                if (args.Length != 3 || !args[2].StartsWith("Local\\LightTools.Convert.", StringComparison.Ordinal)) return 2;
                using (EventWaitHandle gate = EventWaitHandle.OpenExisting(args[2])) if (!gate.WaitOne(10000)) return 2;
                if (new FileInfo(args[1]).Length > 16384) return 2;
                request = new JavaScriptSerializer().Deserialize<Request>(File.ReadAllText(args[1]));
                if (request == null || !Enum.IsDefined(typeof(PictureFormat), request.Format)) return 2;
                ImageConversion.EncodeToNewFile(request.Source, request.Staged, request.Format);
                File.WriteAllText(request.Report, "OK"); return 0;
            }
            catch (Exception e)
            {
                if (request != null) try { File.WriteAllText(request.Report, e is InvalidOperationException ? e.Message : "图片无法转换，文件可能损坏或编码不受支持。"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return 1;
            }
        }
        internal static void Convert(string executable, string source, string destination, PictureFormat format, CancellationToken cancellation, int milliseconds = 20000)
        {
            cancellation.ThrowIfCancellationRequested(); ImageConversion.ValidateDestination(source, destination, format);
            source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
            string folder = Path.Combine(Path.GetTempPath(), "LightTools-convert-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            string requestFile = Path.Combine(folder, "request.json"), report = Path.Combine(folder, "result.txt");
            string staged = Path.Combine(Path.GetDirectoryName(destination), ".lighttools-" + Guid.NewGuid().ToString("N") + ".tmp");
            string eventName = "Local\\LightTools.Convert." + Guid.NewGuid().ToString("N");
            Interlocked.Increment(ref active);
            try
            {
                File.WriteAllText(requestFile, new JavaScriptSerializer().Serialize(new Request { Source = source, Staged = staged, Report = report, Format = format }));
                using (EventWaitHandle gate = new EventWaitHandle(false, EventResetMode.ManualReset, eventName))
                using (WorkerBudget budget = new WorkerBudget())
                using (Process process = new Process { StartInfo = new ProcessStartInfo(executable, "--convert-worker \"" + requestFile + "\" \"" + eventName + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable) } })
                {
                    process.Start();
                    try
                    {
                        budget.Attach(process); gate.Set(); Stopwatch watch = Stopwatch.StartNew();
                        while (true)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            if (watch.ElapsedMilliseconds >= milliseconds) throw new InvalidOperationException("转换超时，已停止处理，请尝试较小或重新导出的图片。");
                            if (process.WaitForExit(50)) break;
                        }
                        cancellation.ThrowIfCancellationRequested();
                        if (process.ExitCode != 0 || !File.Exists(report) || new FileInfo(report).Length > 4096 || File.ReadAllText(report) != "OK")
                        {
                            string error = File.Exists(report) && new FileInfo(report).Length <= 4096 ? File.ReadAllText(report) : "转换进程已停止，图片可能损坏或超过资源限制。";
                            throw new InvalidOperationException(error);
                        }
                        // Move refuses an existing path even if one appeared after the dialog.
                        File.Move(staged, destination);
                    }
                    finally { if (!process.HasExited) { try { process.Kill(); } catch (InvalidOperationException) { } process.WaitForExit(5000); } }
                }
            }
            finally
            {
                foreach (string file in new[] { staged, requestFile, report }) try { if (File.Exists(file)) File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                try { Directory.Delete(folder); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                Interlocked.Decrement(ref active);
            }
        }
    }
}
