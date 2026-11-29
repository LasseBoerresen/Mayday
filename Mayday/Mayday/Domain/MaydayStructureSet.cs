using System.Collections;
using Generic;
using RobotDomain.Time;
using static Mayday.Domain.MaydayLegId;

namespace Mayday.Domain;

public record MaydayStructureSet<T>(T RF, T RC, T RB, T LF, T LC, T LB) : IEnumerable<T>
{
    public static MaydayStructureSet<T> FromSingle(T value) => new(value, value, value, value, value, value);
    
    public static MaydayStructureSet<T> FromEnumerable(IEnumerable<T> valuesPerleg)
    {
        var valuesPerLegList = valuesPerleg.ToList();
    
        return new(
            RF: valuesPerLegList[0],
            RC: valuesPerLegList[1],
            RB: valuesPerLegList[2],
            LF: valuesPerLegList[3],
            LC: valuesPerLegList[4],
            LB: valuesPerLegList[5]);
    }

    public static MaydayStructureSet<T> FromLegDict(IDictionary<MaydayLegId, T> legDict)
    {
        return new(
            RF: legDict[RightFront],
            RC: legDict[RightCenter],
            RB: legDict[RightBack],
            LF: legDict[LeftFront],
            LC: legDict[LeftCenter],
            LB: legDict[LeftBack]);
    }

    public static MaydayStructureSet<T> FromLegProperties(
        IEnumerable<LegProperty<T>> properties)
    {
        var propertyList = properties.ToList();
    
        return new(
            RF: propertyList[0].Value,
            RC: propertyList[1].Value,
            RB: propertyList[2].Value,
            LF: propertyList[3].Value,
            LC: propertyList[4].Value,
            LB: propertyList[5].Value);
    }

    public OrderedDictionary<MaydayLegId, T> ToLegDict()
    {
        return new OrderedDictionary<MaydayLegId, T>
        {
            { RightFront, RF },
            { RightCenter, RC },
            { RightBack, RB },
            { LeftFront, LF },
            { LeftCenter, LC },
            { LeftBack, LB },
        };
    }

    public IEnumerable<LegProperty<T>> ToLegProperties()
    {
        return
        [
            new(RightFront, RF),
            new(RightCenter, RC),
            new(RightBack, RB),
            new(LeftFront, LF),
            new(LeftCenter, LC),
            new(LeftBack, LB),
        ];
    }

    public MaydayStructureSet<U> Map<U>(Func<T, U> mapper)
    {
        return MaydayStructureSet<U>.FromLegDict(ToLegDict().MapValue(mapper));
    }

    public MaydayStructureSet<U> Map<U>(Func<LegProperty<T>, LegProperty<U>> mapper)
    {
        return ToLegProperties()
            .Map(mapper)
            .ToMaydayStructureSet();
    }

    public MaydayStructureSet<V> CombineWith<U, V>(MaydayStructureSet<U> other, Func<T, U, V> combiner)
    {
        return new MaydayStructureSet<V>(
            combiner(RF, other.RF),
            combiner(RC, other.RC),
            combiner(RB, other.RB),
            combiner(LF, other.LF),
            combiner(LC, other.LC),
            combiner(LB, other.LB));
    }

    public IEnumerator<T> GetEnumerator()
    {
        return ToLegProperties().Select(lp => lp.Value).GetEnumerator();
    }

    public override string ToString()
    {
        return $"{GetType().Name}:\n" 
            + $"\tRF: {RF},\n" 
            + $"\tRC: {RC},\n" 
            + $"\tRB: {RB},\n" 
            + $"\tLF: {LF},\n" 
            + $"\tLC: {LC},\n" 
            + $"\tLB: {LB}";
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    public T this[MaydayLegId legId] => ToLegDict()[legId];
}

public static class MayDayStructureSetExtensions
{
    public static MaydayStructureSet<Timed<T>> Sequence<T>(
        this Timed<MaydayStructureSet<T>> timedSet)
    {
        var enumerableOfTimedT = timedSet
            .Map(set => set.AsEnumerable())
            .Sequence();
        
        return MaydayStructureSet<Timed<T>>.FromEnumerable(enumerableOfTimedT);
    }
}