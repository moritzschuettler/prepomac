// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Management;
using System.ComponentModel;
using CaeGlobals;

namespace CaeJob
{
    //[Serializable]
    //public enum JobStatus
    //{
    //    None,
    //    InQueue,
    //    Running,
    //    OK,
    //    Killed,
    //    TimedOut,
    //    Failed
    //}

    [PmxType(6004)]
    public class ExecutableJob : NamedClass
    {
        // Variables                                                                                                                
        [PmxKey(0)] protected string _workDirectory;
        [PmxKey(1)] protected string _executable;
        [PmxKey(2)] protected string _argument;
        [PmxKey(3)] protected JobStatus _jobStatus;
        //
        [NonSerialized] protected Stopwatch _watch;
        [NonSerialized] protected Stopwatch _updateWatch;   // timer does not tick - use update watch
        [NonSerialized] private Process _exe;
        [NonSerialized] AutoResetEvent _outputWaitHandle;
        [NonSerialized] AutoResetEvent _errorWaitHandle;
        [NonSerialized] private StringBuilder _sbOutput;
        [NonSerialized] private string _outputFileName;
        [NonSerialized] private string _errorFileName;
        [NonSerialized] private object _myLock;
        [NonSerialized] private bool _allowConcurrentRuns;
        [NonSerialized] private TimeSpan _timeLimit;


        // Properties
        public override string Name
        {
            get { return base.Name; }
            set
            {
                base.Name = value;
                _argument = Name;
            }
        }
        public string WorkDirectory
        {
            get { return _workDirectory; }
            set { _workDirectory = value; }
        }
        public string Executable
        {
            get { return _executable; }
            set { _executable = value; }
        }
        public string Argument
        {
            get { return _argument; }
            set { _argument = value; }
        }
        public JobStatus JobStatus { get { return _jobStatus; } }
        /// <summary>
        /// Runs the executable while another process runs it, instead of waiting for that one to end.
        /// </summary>
        public bool AllowConcurrentRuns { get { return _allowConcurrentRuns; } set { _allowConcurrentRuns = value; } }
        /// <summary>
        /// How long the executable may run before it is stopped and the job ends as timed out.
        /// </summary>
        public TimeSpan TimeLimit { get { return _timeLimit; } set { _timeLimit = value; } }
        public string OutputData
        {
            get
            {
                try
                {
                    if (_sbOutput != null)
                    {
                        if (_myLock == null) _myLock = new object();
                        lock (_myLock) return _sbOutput.ToString();
                    }
                    else return null;
                }
                catch
                {
                    return null;
                }
            }
        }
        /// <summary>
        /// What the executable wrote to its standard error, which is where an executable of this solution
        /// writes the reason it failed.
        /// </summary>
        public string ErrorData
        {
            get
            {
                try
                {
                    if (_errorFileName != null && File.Exists(_errorFileName)) return File.ReadAllText(_errorFileName);
                    else return null;
                }
                catch
                {
                    return null;
                }
            }
        }


        // Events                                                                                                                           
        public event Action<string> AppendOutput;


        // Constructor                                                                                                              
        public ExecutableJob(string name, string executable, string argument, string workDirectory)
            : base(name)
        {
            _executable = executable;
            _argument = argument;
            _workDirectory = workDirectory;
            //
            _exe = null;
            _jobStatus = JobStatus.None;
            _watch = null;
            _updateWatch = null;
            _sbOutput = null;
            _allowConcurrentRuns = false;
            _timeLimit = TimeSpan.FromDays(21);
        }


        // Methods                                                                                                                  
        public void Submit()
        {
            if (_myLock == null) _myLock = new object();
            lock (_myLock)
            {
                if (_sbOutput == null) _sbOutput = new StringBuilder();
                _sbOutput.Clear();
            }
            //
            AddDataToOutput("Running command: " + _executable + " " + _argument);
            //
            _watch = new Stopwatch();
            _updateWatch = new Stopwatch();
            //
            _jobStatus = JobStatus.Running;
            //
            _watch.Start();
            _updateWatch.Start();
            //
            Run();
            //
            RunCompleted();
        }
        private void Run()
        {
            if (!File.Exists(_executable)) throw new Exception("The file '" + _executable + "' does not exist.");
            if (!_allowConcurrentRuns && !Tools.WaitForFileToUnlock(_executable, 5000))
                throw new Exception("The mesher is busy.");
            //
            string tmpName = Path.GetFileName(Name);
            _outputFileName = Path.Combine(_workDirectory, "_output_" + tmpName + ".txt");
            _errorFileName = Path.Combine(_workDirectory, "_error_" + tmpName + ".txt");
            //
            if (File.Exists(_outputFileName)) File.Delete(_outputFileName);
            if (File.Exists(_errorFileName)) File.Delete(_errorFileName);
            //
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.CreateNoWindow = true;
            psi.FileName = _executable;
            psi.Arguments = _argument;
            psi.WorkingDirectory = _workDirectory;
            psi.WindowStyle = ProcessWindowStyle.Normal;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardInput = true;   // sometimes needed
            psi.RedirectStandardError = true;
            //
            Debug.WriteLine(DateTime.Now + "   Start proces: " + tmpName + " in: " + _workDirectory);
            //
            _exe = new Process();
            _exe.StartInfo = psi;
            //
            _outputWaitHandle = new AutoResetEvent(false);
            _errorWaitHandle = new AutoResetEvent(false);
            {
                _exe.OutputDataReceived += _exe_OutputDataReceived;
                _exe.ErrorDataReceived += _exe_ErrorDataReceived;
                //
                _exe.Start();
                ChildProcessJob.Add(_exe);
                _exe.BeginOutputReadLine();
                _exe.BeginErrorReadLine();
                //
                int ms = (int)Math.Min(int.MaxValue, _timeLimit.TotalMilliseconds);
                //
                if (_exe.WaitForExit(ms) && _outputWaitHandle.WaitOne(ms) && _errorWaitHandle.WaitOne(ms))
                {
                    // Process completed. Check process. ExitCode here. After Kill() _jobStatus is Killed
                    if (_jobStatus == JobStatus.Running)
                    {
                        _jobStatus = JobStatus.OK;
                        if (_exe.ExitCode != 0) _jobStatus = JobStatus.Failed;
                    }
                }
                else
                {
                    Kill("The run was stopped after the time limit of " + _timeLimit.TotalMinutes + " min.");
                    _jobStatus = JobStatus.TimedOut;
                }
                _exe.Close();
            }
        }
        private void RunCompatible()
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = _executable;
            psi.Arguments = _argument;
            psi.WorkingDirectory = _workDirectory;
            psi.UseShellExecute = false;
            //
            //SetEnvironmentVariables(psi);
            //
            _exe = new Process();
            _exe.StartInfo = psi;
            _exe.Start();
            ChildProcessJob.Add(_exe);
            //
            int ms = 1000 * 3600 * 24 * 7 * 3; // 3 weeks
            if (_exe.WaitForExit(ms))
            {
                // Process completed. Check process.ExitCode here.

                // after Kill() _jobStatus is Killed
                _jobStatus = JobStatus.OK;
            }
            else
            {
                // Timed out.
                Kill("Time out.");
                //Debug.WriteLine(DateTime.Now + "   Timeout proces: " + Name + " in: " + _workDirectory);
                _jobStatus = JobStatus.TimedOut;
            }
            _exe.Close();
        }
        private void _exe_ErrorDataReceived(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null)
            {
                // The safe wait handle closes on kill
                if (!_errorWaitHandle.SafeWaitHandle.IsClosed) _errorWaitHandle.Set();
            }
            else
            {
                File.AppendAllText(_errorFileName, e.Data + Environment.NewLine);
                AddDataToOutput(e.Data);
            }
        }
        private void _exe_OutputDataReceived(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null)
            {
                // The safe wait handle closes on kill
                if (!_outputWaitHandle.SafeWaitHandle.IsClosed) _outputWaitHandle.Set();
            }
            else
            {
                AddDataToOutput(e.Data);
            }
        }
        void RunCompleted()
        {
            _watch.Stop();
            _updateWatch.Stop();
            //
            AddDataToOutput("");
            AddDataToOutput("Elapsed time [s]: " + _watch.Elapsed.TotalSeconds.ToString());
            //
            UpdateOutput();
            // Dereference the link to otheh objects
            AppendOutput = null;
        }
        //
        public void Kill(string message)
        {
            try
            {
                if (_exe != null)
                {
                    AddDataToOutput(message);
                    //
                    _watch.Stop();
                    _updateWatch.Stop();
                    //
                    _jobStatus = JobStatus.Killed;  // this has to be here before _exe.Kill, to return the correct status
                    //
                    KillAllProcessesSpawnedBy((UInt32)_exe.Id);
                    //
                    _exe.Kill();
                }
            }
            catch
            { }
            finally
            {
                // Dereference the link to other objects
                AppendOutput = null;
            }
        }
        private static void KillChildProcessesUnix(UInt32 parentProcessId)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("pgrep", "-P " + parentProcessId);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                string output;
                using (Process pgrep = Process.Start(psi))
                {
                    output = pgrep.StandardOutput.ReadToEnd();
                    pgrep.WaitForExit();
                }
                foreach (var line in output.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(line.Trim(), out int childProcessId) && childProcessId != Process.GetCurrentProcess().Id)
                    {
                        KillChildProcessesUnix((UInt32)childProcessId);
                        try { Process.GetProcessById(childProcessId).Kill(); }
                        catch { }
                    }
                }
            }
            catch
            {
            }
        }
        private static void KillAllProcessesSpawnedBy(UInt32 parentProcessId)
        {
            // NOTE: Process Ids are reused!
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                // No WMI outside Windows: the child processes are found with pgrep
                KillChildProcessesUnix(parentProcessId);
                return;
            }
            ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "SELECT * " +
                "FROM Win32_Process " +
                "WHERE ParentProcessId=" + parentProcessId);
            ManagementObjectCollection collection = searcher.Get();
            if (collection.Count > 0)
            {
                foreach (var item in collection)
                {
                    UInt32 childProcessId = (UInt32)item["ProcessId"];
                    if ((int)childProcessId != Process.GetCurrentProcess().Id)
                    {

                        KillAllProcessesSpawnedBy(childProcessId);

                        try
                        {
                            Process childProcess = Process.GetProcessById((int)childProcessId);
                            childProcess.Kill();
                            childProcess.WaitForExit(5000);
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }
        private void AddDataToOutput(string data)
        {
            if (_myLock == null) _myLock = new object();
            lock (_myLock) _sbOutput.AppendLine(data);
            //
            if (_updateWatch != null && _updateWatch.ElapsedMilliseconds > 1000)
            {
                UpdateOutput();
                _updateWatch.Restart();
            }
        }
        void UpdateOutput()
        {
            try
            {
                // The text is taken and cleared under one lock: read before it, the same text was handed on twice
                // when the reader of the process and the end of the run met here
                string data;
                if (_myLock == null) _myLock = new object();
                lock (_myLock)
                {
                    data = _sbOutput.ToString();
                    //if (Tools.WaitForFileToUnlock(_outputFileName, 5000))
                    if (_outputFileName != null)
                    {
                        File.AppendAllText(_outputFileName, data);
                        _sbOutput.Clear();
                    }
                }
                AppendOutput?.Invoke(data);
            }
            catch { }
        }
    }
}
