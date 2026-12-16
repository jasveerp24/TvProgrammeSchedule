namespace TvProgrammeSchedulingSystem.DataStructures;

// What SnapshotCache needs from a hash table.
// UserHashTable, ChannelHashTable, GenreHashTable, SeriesHashTable, ProgrammeAvlTree
// and ScheduleAvlTree implement it.
public interface IIdTable<T> where T : class
{
    // Finds the item with this ID, or returns null when there is none.
    T? FindById(int id);

    // Adds the item, or replaces the one with the same ID
    void Put(T item);

    // Removes the item with this ID. Returns false when there is no such item.
    bool Delete(int id);

    // Returns every item in a new array.
    T[] ToArray();
}
