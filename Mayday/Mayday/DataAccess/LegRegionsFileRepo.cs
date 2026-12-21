using System.Security.Cryptography;
using System.Text.Json;
using LanguageExt;
using Mayday.Domain.MotionPlanning;
using static LanguageExt.Prelude;

namespace Mayday.DataAccess;

/// <summary>
/// Saves the legs' regions of one posture map file as a JSON file. What it saves is keyed by the build key and by the
/// SHA-256 of the posture map file's bytes, so a changed map, or a changed build, loads nothing.
/// </summary>
/// <param name="regionsFileInfo">The file the regions are saved in.</param>
/// <param name="mapFileInfo">The posture map file the regions are worked out from; read, never written.</param>
public class LegRegionsFileRepo(FileInfo regionsFileInfo, FileInfo mapFileInfo) : LegRegionsRepo
{
    /// <summary>The file name of the regions of the map the robot uses, saved beside it.</summary>
    public const string DefaultRegionsFileName = "DefaultLegRegions.json";

    /// <summary>
    /// A repo for the regions of the map the robot uses: <see cref="DefaultRegionsFileName"/> beside
    /// <see cref="LegPostureByPositionMapFileRepo.DefaultMapFileName"/>, both in <paramref name="directory"/>.
    /// </summary>
    public static LegRegionsFileRepo ForDefaultMapIn(DirectoryInfo directory) =>
        new(
            new FileInfo(Path.Combine(directory.FullName, DefaultRegionsFileName)),
            new FileInfo(Path.Combine(directory.FullName, LegPostureByPositionMapFileRepo.DefaultMapFileName)));

    /// <inheritdoc />
    /// <remarks>Hashes the map file and reads the regions file, if there is one.</remarks>
    /// <exception cref="JsonException">The regions file is not a saved regions object.</exception>
    /// <exception cref="InvalidOperationException">The regions file holds JSON <c>null</c>.</exception>
    /// <exception cref="FormatException">A leg name in the regions file names no leg.</exception>
    public Option<LegReachSurvey> Load(string buildKey)
    {
        if (!File.Exists(regionsFileInfo.FullName))
            return None;

        var dao = JsonSerializer.Deserialize<LegRegionsDao>(File.ReadAllText(regionsFileInfo.FullName))
            ?? throw new InvalidOperationException($"Failed to deserialize file {regionsFileInfo}");

        return dao.Key == KeyFor(buildKey) ? dao.ToDomain() : None;
    }

    /// <inheritdoc />
    /// <remarks>Hashes the map file and creates or replaces the regions file, never leaving half of one.</remarks>
    public void Store(string buildKey, LegReachSurvey survey)
    {
        var json = JsonSerializer.Serialize(LegRegionsDao.FromDomain(KeyFor(buildKey), survey));

        // Written beside the file and moved over it, so a process stopped while saving leaves the old file whole: a
        // half-written one would stop every later start, which loads it.
        var temporaryPath = regionsFileInfo.FullName + ".tmp";
        File.WriteAllText(temporaryPath, json);
        File.Move(temporaryPath, regionsFileInfo.FullName, overwrite: true);
    }

    string KeyFor(string buildKey) => $"{buildKey}; map SHA-256 {MapHash()}";

    string MapHash()
    {
        using var map = File.OpenRead(mapFileInfo.FullName);
        return Convert.ToHexString(SHA256.HashData(map));
    }
}
