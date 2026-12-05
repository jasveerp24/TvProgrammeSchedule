namespace TvProgrammeSchedulingSystem.DataStructures;

// What SnapshotCache needs from a hash table.
// UserHashTable, ChannelHashTable, GenreHashTable, SeriesHashTable, ProgrammeAvlTree
// and ScheduleAvlTree implement it.
public interface IIdTable<T> where T : class
{
    T? FindById(int id);

    // Adds the item, or replaces the one with the same ID
    void Put(T item);

    bool Delete(int id);

    T[] ToArray();
}
