using System.Collections.Frozen;
using System.Text.Json;
using Generic;
using Mayday.DataAccess.Geometry;
using Mayday.Domain;

namespace Mayday.DataAccess;

public class LegPostureByPositionMapFileRepo(FileInfo mapFileInfo) : LegPostureByPositionMapRepo
{
    /// <summary>The file name of the map the robot uses, copied to the output directory of each referencing project.</summary>
    public const string DefaultMapFileName = "DefaultLegPostureByPositionMap.json";

    /// <summary>A repo for the map the robot uses, <see cref="DefaultMapFileName"/> in <paramref name="directory"/>.</summary>
    public static LegPostureByPositionMapFileRepo ForDefaultMapIn(DirectoryInfo directory) =>
        new(new FileInfo(Path.Combine(directory.FullName, DefaultMapFileName)));

    public LegPostureByPositionMap Load()
    {
        var json = File.ReadAllText(mapFileInfo.FullName);
        
        // Must deserialize key to string first, because json cannot have non-string keys.
        var deserializedStringKey = JsonSerializer.Deserialize<Dictionary<string, List<MaydayLegPostureDao>>>(json)
            ?? throw new InvalidOperationException($"Failed to deserialize file {mapFileInfo}");

        var deserializedXyzDaoKey = deserializedStringKey.ToDictionary(
            kvp => XyzDao.FromKey(kvp.Key), 
            kvp => kvp.Value);

        var mapDict = deserializedXyzDaoKey.ToFrozenDictionary(
            kvp => kvp.Key.ToDomain(),
            kvp => kvp.Value.Map(legPostureDao => legPostureDao.ToDomain()).ToList()); 

        return new LegPostureByPositionMapDictImpl(mapDict);
    }

    public void Store(LegPostureByPositionMapDictImpl map)
    {
        var serializable = map.Map
            .OrderBy(kvp => kvp.Key.X.Meters)
            .ThenBy(kvp => kvp.Key.Y.Meters)
            .ThenBy(kvp => kvp.Key.Z.Meters)
            .ToDictionary(
                kvp => XyzDao.FromDomain(kvp.Key).ToKey(),
                kvp => kvp.Value.Map(MaydayLegPostureDao.FromDomain));

        var json = JsonSerializer.Serialize(serializable, SerializerOptions);

        File.WriteAllText(mapFileInfo.FullName, json);
    }
    
    static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
}