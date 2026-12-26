using BUtil.Core;
using BUtil.Core.FileSystem;
using BUtil.Core.Localization;
using BUtil.Core.Logs;
using BUtil.Interop.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Options;
using BUtil.Core.Services;
using BUtil.Interop.Tasks;
using butilc;
using System;
using System.Globalization;
using System.IO;

class Controller
{
    private string _taskName = string.Empty;
    private PowerTask _powerTask = PowerTask.None;
    private bool _hideConsole;

    public Controller ParseCommandLineArguments(string[]? args)
    {
        const string _shutdown = "ShutDown";
        const string _logOff = "LogOff";
        const string _reboot = "Reboot";
        const string _taskCommandLineArgument = "Task=";

        args ??= [];

        if (args.Length == 0)
        {
            _taskName = InteractiveConsoleMode.Run();
            return this;
        }

        // Technical commands

        if (args.Length == 3 && args[0].Cmp("decrypt"))
        {
            var inputFile = args[1];
            var password = args[2];

            DecryptTechnicalCommand(inputFile, password);
        }

        if (args.Length == 3 && args[0].Cmp("encrypt"))
        {
            var inputFile = args[1];
            var password = args[2];

            EncryptTechnicalCommand(inputFile, password);
        }

        if (args.Length == 2 && args[0].Cmp("decode"))
        {
            var inputFile = args[1];

            DecodeBrotliTechnicalCommand(inputFile);
        }

        if (args.Length == 2 && args[0].Cmp("encode"))
        {
            var inputFile = args[1];

            EncodeBrotliTechnicalCommand(inputFile);
        }

        //

        foreach (string argument in args)
        {
            if (argument.StartsWith(_taskCommandLineArgument, StringComparison.InvariantCultureIgnoreCase))
            {
                _taskName = argument[_taskCommandLineArgument.Length..];
                continue;
            }
            else if (ArgumentIs(argument, _shutdown))
            {
                _powerTask = PowerTask.Shutdown;
            }
            else if (ArgumentIs(argument, _logOff))
            {
                _powerTask = PowerTask.LogOff;
            }
            else if (ArgumentIs(argument, _reboot))
            {
                _powerTask = PowerTask.Reboot;
            }
            else if (ArgumentIs(argument, SchedulerLaunchArguments.HideConsole))
            {
                _hideConsole = true;
            }
            else
            {
                var log = new ConsoleLog();
                log.WriteLine(LoggingEvent.Debug, argument);
                log.WriteLine(LoggingEvent.Error, Resources.CommandLineArguments_Invalid);
                log.WriteLine(LoggingEvent.Debug, string.Format(Resources.CommandLineArguments_Help, ApplicationLinks.HomePage));
                log.Close(false);
                Environment.Exit(-1);
            }
        }

        if (string.IsNullOrWhiteSpace(_taskName))
        {
            var log = new ConsoleLog();
            log.WriteLine(LoggingEvent.Error, Resources.CommandLineArguments_Invalid);
            log.WriteLine(LoggingEvent.Debug, string.Format(Resources.CommandLineArguments_Help, ApplicationLinks.HomePage));
            log.Close(false);
            Environment.Exit(-1);
        }

        if (!FileNameValidator.IsValid(_taskName))
        {
            var log = new ConsoleLog();
            log.WriteLine(LoggingEvent.Error, Resources.Name_Field_Validation);
            log.Close(false);
            Environment.Exit(-1);
        }

        return this;
    }

    private static void DecodeBrotliTechnicalCommand(string inputFile)
    {
        var log = new ConsoleLog();

        if (!File.Exists(inputFile))
        {
            log.WriteLine(LoggingEvent.Error, Resources.TechnicalTool_Error_FileNotFound + Environment.NewLine + inputFile);
            log.Close(false);
            Environment.Exit(-1);
        }

        if (!inputFile.EndsWith(".brotli"))
        {
            log.WriteLine(LoggingEvent.Error, Resources.TechnicalTool_FileFilter_Brotli);
            log.Close(false);
            Environment.Exit(-1);
        }

        var outputFile = inputFile[..^".brotli".Length]; ;

        using var ioc = new CommonServicesIoc(log, (s) => { });
        ioc.CompressionService.DecompressBrotliFile(inputFile, outputFile);
        log.Close(true);
        Environment.Exit(0);
    }

    private static void EncodeBrotliTechnicalCommand(string inputFile)
    {
        var log = new ConsoleLog();

        if (!File.Exists(inputFile))
        {
            log.WriteLine(LoggingEvent.Error, Resources.TechnicalTool_Error_FileNotFound + Environment.NewLine + inputFile);
            log.Close(false);
            Environment.Exit(-1);
        }

        var outputFile = inputFile + ".brotli";

        using var ioc = new CommonServicesIoc(log, (s) => { });
        ioc.CompressionService.CompressBrotliFile(inputFile, outputFile);
        log.Close(true);
        Environment.Exit(0);
    }

    private static void DecryptTechnicalCommand(string inputFile, string password)
    {
        var log = new ConsoleLog();

        if (!File.Exists(inputFile))
        {
            log.WriteLine(LoggingEvent.Error, Resources.TechnicalTool_Error_FileNotFound + Environment.NewLine + inputFile);
            log.Close(false);
            Environment.Exit(-1);
        }

        var extension = EncryptedExtension(inputFile);
        if (extension == null)
        {
            log.WriteLine(LoggingEvent.Error, string.Format(Resources.TechnicalTool_FileFilter_Aes256V1, SourceItemHelper.AES256V1Extension + ", *." + SourceItemHelper.AES256V2Extension));
            log.Close(false);
            Environment.Exit(-1);
        }

        var outputFile = inputFile[..^("." + extension).Length];

        using var ioc = new CommonServicesIoc(log, (s) => { });
        try
        {
            ioc.EncryptionService.DecryptAes256File(inputFile, outputFile, password);
        }
        catch (Exception e)
        {
            log.WriteLine(LoggingEvent.Error, e.Message);
            log.Close(false);
            Environment.Exit(-1);
        }
        log.Close(true);
        Environment.Exit(0);
    }

    private static void EncryptTechnicalCommand(string inputFile, string password)
    {
        var log = new ConsoleLog();

        if (!File.Exists(inputFile))
        {
            log.WriteLine(LoggingEvent.Error, Resources.TechnicalTool_Error_FileNotFound + Environment.NewLine + inputFile);
            log.Close(false);
            Environment.Exit(-1);
        }

        var outputFile = inputFile + "." + SourceItemHelper.AES256V2Extension;

        using var ioc = new CommonServicesIoc(log, (s) => { });
        ioc.EncryptionService.EncryptAes256File(inputFile, outputFile, password);
        log.Close(true);
        Environment.Exit(0);
    }

    private static string? EncryptedExtension(string inputFile)
    {
        if (inputFile.EndsWith("." + SourceItemHelper.AES256V2Extension, StringComparison.OrdinalIgnoreCase))
            return SourceItemHelper.AES256V2Extension;
        if (inputFile.EndsWith("." + SourceItemHelper.AES256V1Extension, StringComparison.OrdinalIgnoreCase))
            return SourceItemHelper.AES256V1Extension;
        return null;
    }

    private static bool ArgumentIs(string enteredArg, string expectedArg)
    {
        return string.Compare(enteredArg, expectedArg, true, CultureInfo.InvariantCulture) == 0;
    }

    public void Launch()
    {
        if (_hideConsole)
        {
            PlatformSpecificExperience.Instance.GetConsoleWindowService()?.Hide();
        }

        var events = new BUtil.Interop.Tasks.Events.TaskEvents();
        var progressConsoleLog = _hideConsole ? null : new ProgressConsoleLog(events);
        ILog log = _hideConsole ? new FileLog(_taskName) : new ChainLog(_taskName, progressConsoleLog!);
        string? lastMinuteMessage = null;
        bool isSuccess = false;
        log.Open();
        try
        {
            var backupTaskStoreService = new TaskStore(new LocalFileSystem());
            var task = backupTaskStoreService.Load(_taskName, out var isNotFound, out var isNotSupported)!;
            if (isNotFound)
            {
                log.WriteLine(LoggingEvent.Error, string.Format(Resources.Task_Validation_NotFound, _taskName));
                Environment.Exit(-1);
            }
            if (isNotSupported)
            {
                log.WriteLine(LoggingEvent.Error, Resources.Task_Validation_NotSupported);
                Environment.Exit(-1);
            }

            var actualTask = TaskProviderRegistry.Create(log, task, events, x => lastMinuteMessage = x);
            progressConsoleLog?.Attach(actualTask);
            actualTask.Execute();
            isSuccess = actualTask.IsSuccess;
        }
        finally
        {
            log.Close(isSuccess);
            if (lastMinuteMessage != null)
                Console.WriteLine(lastMinuteMessage);
        }
        PlatformSpecificExperience.Instance.SessionService.DoTask(_powerTask);
    }
}
