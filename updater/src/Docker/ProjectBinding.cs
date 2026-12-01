using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Docker;

// /state/project-binding.json: which host folder the updater's /project mount showed while the app still
// carried the host's own path in its Compose label "com.docker.compose.project.working_dir".
//
// Why it exists: the updater recreates the app with "docker compose --project-directory /project", so after
// the first one-click update the label says "/project" (a path inside the updater), which says nothing about
// the host folder any more. Without a record, "the label is /project" would be accepted whatever folder the
// updater has mounted. With it, the check stays as strict as before: the folder mounted now must be the folder
// that was verified against the host label earlier. Private to the updater (/state), validated when read.
public sealed record ProjectBinding(int Schema, string Project, string HostDirectory)
{
    public const string FileName = "project-binding.json";
    private const int MaxBytes = 8 * 1024;

    public static string PathOf(UpdaterOptions options) => options.StateDir.TrimEnd('/') + "/" + FileName;

    public static ProjectBinding? Read(IFileSystem fs, UpdaterOptions options)
    {
        try
        {
            var path = PathOf(options);
            if (!fs.FileExists(path)) return null;
            var binding = JsonSerializer.Deserialize(fs.ReadAllBytes(path, MaxBytes), ProjectBindingJsonContext.Default.ProjectBinding);
            return binding is not null && IsValid(binding) ? binding : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    // Writes the record when it differs from the one on disk. A state folder that cannot be written is not an
    // error here: the next resolve simply has no record and, after an update, asks for "docker compose up -d".
    public static void Remember(IFileSystem fs, UpdaterOptions options, string project, string hostDirectory)
    {
        var binding = new ProjectBinding(1, project, hostDirectory);
        if (!IsValid(binding) || Read(fs, options) == binding) return;
        try { fs.WriteAtomic(PathOf(options), JsonSerializer.SerializeToUtf8Bytes(binding, ProjectBindingJsonContext.Default.ProjectBinding)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool IsValid(ProjectBinding b) =>
        b.Schema == 1 && UpdaterOptions.ServiceNamePattern().IsMatch(b.Project ?? "") &&
        !string.IsNullOrEmpty(b.HostDirectory) && b.HostDirectory.Length <= 4096 && !b.HostDirectory.Any(char.IsControl);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = true)]
[JsonSerializable(typeof(ProjectBinding))]
internal sealed partial class ProjectBindingJsonContext : JsonSerializerContext;
