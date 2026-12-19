using System.Net.Http;
using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

// Eval-раннер AI-назначения кодов: прогоняет прод-конвейер AssignerClass
// (PromptBuilder → OpenAiCompatibleClient → AiResponseParser → AiAssignmentService)
// на фиксированных кейсах и считает точность. Провайдер и модель — из env,
// поэтому один и тот же набор кейсов можно гонять на разных моделях и при
// правках промпта: счётчик точности покажет, стала ли правка лучше.
//
//   dotnet run --project tooling/assigner-eval [--cases path] [--fail-under 70] [--dry-run]
//
// Env:
//   ASSIGNER_EVAL_BASE_URL          — OpenAI-совместимый endpoint (дефолт https://api.deepseek.com/v1)
//   ASSIGNER_EVAL_API_KEY           — ключ провайдера (обязателен, кроме --dry-run)
//   ASSIGNER_EVAL_MODEL             — модель (дефолт deepseek-flash)
//   ASSIGNER_EVAL_TIMEOUT_SECONDS   — таймаут одного запроса (дефолт 120)
//
// Exit code: 0 при точности >= --fail-under (или в --dry-run), иначе 1 — пригодно для CI.

return await new EvalRunner().RunAsync(args);

internal sealed class EvalRunner
{
    private const string CasesDefault = "evals/cases.json";
    private const string ReportDefault = "evals/report.json";
    private const string ContextVersion = "eval-v1";

    public async Task<int> RunAsync(string[] args)
    {
        var casesPath = CasesDefault;
        var reportPath = ReportDefault;
        var failUnder = 70;
        var batchSize = 20;
        var dryRun = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--cases": casesPath = RequireValue(args, ref i); break;
                case "--report": reportPath = RequireValue(args, ref i); break;
                case "--fail-under": failUnder = int.Parse(RequireValue(args, ref i)); break;
                case "--batch-size": batchSize = int.Parse(RequireValue(args, ref i)); break;
                case "--dry-run": dryRun = true; break;
                default:
                    Console.Error.WriteLine($"неизвестный аргумент: {args[i]}");
                    return 2;
            }
        }

        // Дефолтные пути — относительно папки проекта, а не CWD: раннер запускается из корня репо.
        casesPath = ResolvePath(casesPath);
        reportPath = ResolvePath(reportPath);

        var cases = LoadCases(casesPath);
        if (cases.Count == 0)
        {
            Console.Error.WriteLine($"в {casesPath} нет ни одного кейса");
            return 2;
        }

        var baseUrl = Env("ASSIGNER_EVAL_BASE_URL", AppSettingsDefaults.BaseUrl);
        var apiKey = Environment.GetEnvironmentVariable("ASSIGNER_EVAL_API_KEY");
        var model = Env("ASSIGNER_EVAL_MODEL", AppSettingsDefaults.Model);
        var timeoutSeconds = int.Parse(Env("ASSIGNER_EVAL_TIMEOUT_SECONDS", "120"));

        if (!dryRun && string.IsNullOrWhiteSpace(apiKey))
        {
            Console.Error.WriteLine("не задан ASSIGNER_EVAL_API_KEY (для просмотра промптов используйте --dry-run)");
            return 2;
        }

        if (dryRun)
        {
            return PrintPrompts(cases);
        }

        var outcomes = await RunCasesAsync(cases, baseUrl, apiKey!, model, timeoutSeconds, batchSize);
        var report = BuildReport(outcomes, model, PromptBuilder.PromptVersion);

        WriteReport(reportPath, report);
        PrintSummary(report, failUnder);

        return report.ExactRatePercent >= failUnder ? 0 : 1;
    }

    /// <summary>Печатает системный и пользовательский промпты каждого кейса — для ручной ревизии правок промпта.</summary>
    private static int PrintPrompts(IReadOnlyList<EvalCase> cases)
    {
        foreach (var evalCase in cases)
        {
            var positions = ToPositions(evalCase);
            var descriptors = ToDescriptors(evalCase);

            Console.WriteLine($"=== {evalCase.Id}: system ===");
            Console.WriteLine(PromptBuilder.BuildSystemMessage(positions, BuildProjectContext(evalCase)).Content);
            Console.WriteLine($"=== {evalCase.Id}: user ===");
            Console.WriteLine(PromptBuilder.BuildUserMessage(descriptors).Content);
            Console.WriteLine();
        }

        return 0;
    }

    /// <summary>
    ///     Собирает контекст кейса тем же композитором, что и плагин: встроенные правила всегда идут
    ///     раньше пользовательского файла. Без этого eval проверял бы промпт, которого в продакшене нет.
    /// </summary>
    private static string? BuildProjectContext(EvalCase evalCase)
    {
        var files = string.IsNullOrWhiteSpace(evalCase.ProjectContext)
            ? null
            : new (string FileName, string? Content)[] { ($"{evalCase.Id}.md", evalCase.ProjectContext) };

        return ProjectContextComposer.Compose(files);
    }

    private static async Task<List<CaseOutcome>> RunCasesAsync(
        IReadOnlyList<EvalCase> cases,
        string baseUrl,
        string apiKey,
        string model,
        int timeoutSeconds,
        int batchSize)
    {
        // Один транспорт на весь прогон, как в AiClientFactory.CreateHttpClient:
        // встроенный таймаут HttpClient отключён, таймаут задаёт сам клиент.
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var client = new OpenAiCompatibleClient(http, baseUrl, apiKey, model, timeoutSeconds);

        var outcomes = new List<CaseOutcome>(cases.Count);
        foreach (var evalCase in cases)
        {
            Console.WriteLine($"кейс {evalCase.Id}: {evalCase.Descriptors.Count} элементов, {evalCase.Positions.Count} позиций...");

            // Свежий кеш на кейс: прогон детерминирован и не зависит от порядка кейсов.
            var service = new AiAssignmentService(client, new AiResultCache());
            var outcome = await service.AssignAsync(
                ToDescriptors(evalCase),
                ToPositions(evalCase),
                BuildProjectContext(evalCase),
                ContextVersion,
                model,
                batchSize,
                concurrency: 1,
                CancellationToken.None);

            outcomes.Add(ScoreCase(evalCase, outcome.Assignments));
        }

        return outcomes;
    }

    private static CaseOutcome ScoreCase(EvalCase evalCase, IReadOnlyList<ElementCodeAssignment?> assignments)
    {
        var validCodes = new HashSet<string>(
            evalCase.Positions.Select(position => position.Code.Trim()), StringComparer.Ordinal);
        validCodes.Add(StubCodePlanner.DefaultCode);
        var byId = assignments
            .Where(assignment => assignment is not null)
            .ToDictionary(assignment => assignment!.ElementId, assignment => assignment!);

        var lines = new List<AssignmentLine>();
        foreach (var (idText, expected) in evalCase.Expected)
        {
            if (!long.TryParse(idText, out var elementId))
            {
                lines.Add(new AssignmentLine(elementId, expected, null, null, "bad-id"));
                continue;
            }

            if (!byId.TryGetValue(elementId, out var assignment) || assignment.Code is null)
            {
                lines.Add(new AssignmentLine(elementId, expected, null, null, "uncovered"));
                continue;
            }

            var code = assignment.Code.Trim();
            var valid = validCodes.Contains(code);
            lines.Add(new AssignmentLine(
                elementId, expected, code, valid ? "valid" : "invalid", code == expected ? "exact" : "wrong"));
        }

        return new CaseOutcome(evalCase.Id, lines);
    }

    private static EvalReport BuildReport(List<CaseOutcome> outcomes, string model, string promptVersion)
    {
        var lines = outcomes.SelectMany(outcome => outcome.Lines).ToList();
        var scored = lines.Count(line => line.Status is "exact" or "wrong" or "uncovered" or "invalid");
        var exact = lines.Count(line => line.Status == "exact");
        var valid = lines.Count(line => line.Valid == "valid");
        var covered = lines.Count(line => line.Valid is not null);

        return new EvalReport(
            DateTimeOffset.Now,
            model,
            promptVersion,
            outcomes.Count,
            scored,
            exact,
            valid,
            covered,
            scored == 0 ? 0 : exact * 100.0 / scored,
            outcomes);
    }

    private static void PrintSummary(EvalReport report, int failUnder)
    {
        foreach (var outcome in report.Cases)
        {
            foreach (var line in outcome.Lines.Where(line => line.Status != "exact"))
                Console.WriteLine($"  ✗ #{line.ElementId}: ожидалось {line.Expected}, получено {line.Actual ?? "—"} ({line.Status})");
        }

        Console.WriteLine();
        Console.WriteLine($"точность: {report.ExactRatePercent:F1}% ({report.Exact}/{report.Scored}); " +
                          $"валидных кодов: {report.Valid}/{report.Covered}; порог: {failUnder}%");
    }

    private static void WriteReport(string path, EvalReport report)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        }));
        Console.WriteLine($"отчёт: {Path.GetFullPath(path)}");
    }

    private static List<EvalCase> LoadCases(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            Console.Error.WriteLine($"файл кейсов не найден: {fullPath}");
            Environment.Exit(2);
        }

        var root = JsonSerializer.Deserialize<EvalCasesRoot>(
            File.ReadAllText(fullPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (root?.Cases is null || root.Cases.Count == 0)
        {
            Console.Error.WriteLine($"в {fullPath} нет ни одного кейса");
            Environment.Exit(2);
        }

        return root.Cases;
    }

    private static IReadOnlyList<ClassifierPosition> ToPositions(EvalCase evalCase) =>
        evalCase.Positions
            .Select(position => new ClassifierPosition(position.Code, position.Description))
            .ToList();

    private static IReadOnlyList<ElementDescriptor> ToDescriptors(EvalCase evalCase) =>
        evalCase.Descriptors
            .Select(descriptor => new ElementDescriptor(
                descriptor.ElementId,
                descriptor.TypeId,
                descriptor.Category,
                descriptor.CategoryDisplayName,
                descriptor.FamilyName,
                descriptor.TypeName,
                descriptor.CurrentTypeCode,
                descriptor.Materials,
                descriptor.LevelName,
                descriptor.BoundingBoxDims,
                descriptor.HostName,
                descriptor.ElementName))
            .ToList();

    /// <summary>
    ///     Резолвит относительный путь: сперва от CWD (явный аргумент пользователя), затем от
    ///     папки проекта — дефолтные <c>evals/cases.json</c> и <c>evals/report.json</c> живут
    ///     рядом с раннером, а запускается он из корня репозитория.
    /// </summary>
    private static string ResolvePath(string path)
    {
        if (Path.IsPathRooted(path)) return path;

        var cwdCandidate = Path.GetFullPath(path);
        if (File.Exists(cwdCandidate)) return cwdCandidate;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AssignerEval.csproj")))
                return Path.GetFullPath(Path.Combine(dir.FullName, path));

            dir = dir.Parent;
        }

        return cwdCandidate;
    }

    private static string RequireValue(string[] args, ref int index)
    {
        if (index + 1 >= args.Length)
        {
            Console.Error.WriteLine($"аргумент {args[index]} требует значения");
            Environment.Exit(2);
        }

        return args[++index];
    }

    private static string Env(string name, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    /// <summary>Дефолты провайдера — зеркало AppSettings плагина.</summary>
    private static class AppSettingsDefaults
    {
        public const string BaseUrl = "https://api.deepseek.com/v1";
        public const string Model = "deepseek-flash";
    }

    private sealed record EvalReport(
        DateTimeOffset Timestamp,
        string Model,
        string PromptVersion,
        int CaseCount,
        int Scored,
        int Exact,
        int Valid,
        int Covered,
        double ExactRatePercent,
        IReadOnlyList<CaseOutcome> Cases);

    private sealed record CaseOutcome(string Id, IReadOnlyList<AssignmentLine> Lines);

    private sealed record AssignmentLine(
        long ElementId, string Expected, string? Actual, string? Valid, string Status);
}

internal sealed class EvalCasesRoot
{
    public List<EvalCase> Cases { get; set; } = [];
}

internal sealed class EvalCase
{
    public string Id { get; set; } = string.Empty;
    public List<PositionDto> Positions { get; set; } = [];
    public string? ProjectContext { get; set; }
    public List<DescriptorDto> Descriptors { get; set; } = [];
    public Dictionary<string, string> Expected { get; set; } = [];
}

internal sealed class PositionDto
{
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
}

internal sealed class DescriptorDto
{
    public long ElementId { get; set; }
    public string TypeId { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string CategoryDisplayName { get; set; } = string.Empty;
    public string FamilyName { get; set; } = string.Empty;
    public string TypeName { get; set; } = string.Empty;
    public string? CurrentTypeCode { get; set; }
    public List<string>? Materials { get; set; }
    public string? LevelName { get; set; }
    public string BoundingBoxDims { get; set; } = string.Empty;
    public string? HostName { get; set; }
    public string? ElementName { get; set; }
}
