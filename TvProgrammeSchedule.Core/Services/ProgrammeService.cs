using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Manages programme records in SQL and the in-memory AVL catalogue.
public class ProgrammeService
{
    private readonly DbContextOptions<TvScheduleContext> options;
    private readonly AuthenticationService session;
    private ProgrammeAvlTree? programmeTree;

    public ProgrammeService(DbContextOptions<TvScheduleContext> options, AuthenticationService session)
    {
        if (options == null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (session == null)
        {
            throw new ArgumentNullException(nameof(session));
        }

        this.options = options;
        this.session = session;
    }

    // Build a complete replacement catalogue before making it available.
    private async Task<ProgrammeAvlTree> LoadProgrammesAsync()
    {
        programmeTree = null;
        await using var db = new TvScheduleContext(options);

        List<Programme> programmes = await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .ToListAsync();

        ProgrammeAvlTree newTree = new ProgrammeAvlTree();
        foreach (Programme programme in programmes)
        {
            if (!newTree.InsertProgramme(programme))
            {
                throw new InvalidOperationException("The catalogue contains an invalid programme record.");
            }
        }

        programmeTree = newTree;
        return newTree;
    }

    public async Task<List<Programme>> GetAllAsync()
    {
        Permissions.Require(Permissions.CanView(session));
        ProgrammeAvlTree loadedTree = await LoadProgrammesAsync();

        return loadedTree.GetAllProgrammes()
            .OrderBy(p => p.BroadcastDate)
            .ToList();
    }

    public async Task<Programme?> GetByIdAsync(int id)
    {
        Permissions.Require(Permissions.CanView(session));
        if (id <= 0)
        {
            return null;
        }

        ProgrammeAvlTree? loadedTree = programmeTree;
        if (loadedTree == null)
        {
            loadedTree = await LoadProgrammesAsync();
        }

        return loadedTree.SearchProgramme(id);
    }

    public async Task<List<Programme>> GetByGenreAsync(int genreId)
    {
        Permissions.Require(Permissions.CanView(session));
        await using var db = new TvScheduleContext(options);

        return await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .Where(p => p.GenreId == genreId)
            .OrderBy(p => p.BroadcastDate)
            .ToListAsync();
    }

    public async Task<List<Programme>> GetBySeriesAsync(int seriesId)
    {
        Permissions.Require(Permissions.CanView(session));
        await using var db = new TvScheduleContext(options);

        return await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .Where(p => p.SeriesId == seriesId)
            .OrderBy(p => p.SeasonNumber)
            .ThenBy(p => p.EpisodeNumber)
            .ToListAsync();
    }

    public async Task<Programme> AddAsync(Programme programme)
    {
        Permissions.Require(Permissions.CanManageProgrammes(session));
        Validate(programme);
        if (programme.ProgrammeId != 0)
        {
            throw new ArgumentException("A new programme must not have an existing ID.");
        }

        await using var db = new TvScheduleContext(options);
        await CheckParentsExistAsync(db, programme);

        // Save scalar values only so EF does not insert related entities.
        Programme newProgramme = new Programme();
        ApplyChanges(newProgramme, programme);
        db.Programmes.Add(newProgramme);
        await db.SaveChangesAsync();

        programme.ProgrammeId = newProgramme.ProgrammeId;
        await ApplySavedProgrammeAsync(db, newProgramme.ProgrammeId, true);
        return programme;
    }

    public async Task<bool> UpdateAsync(int id, Programme changes)
    {
        Permissions.Require(Permissions.CanManageProgrammes(session));
        Validate(changes);
        if (id <= 0)
        {
            return false;
        }

        if (changes.ProgrammeId != 0 && changes.ProgrammeId != id)
        {
            throw new ArgumentException("The programme ID cannot be changed.");
        }

        await using var db = new TvScheduleContext(options);
        Programme? programme = await db.Programmes.FindAsync(id);
        if (programme == null)
        {
            programmeTree = null;
            return false;
        }

        await CheckParentsExistAsync(db, changes);
        ApplyChanges(programme, changes);
        await db.SaveChangesAsync();

        await ApplySavedProgrammeAsync(db, id, false);
        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        Permissions.Require(Permissions.CanManageProgrammes(session));
        if (id <= 0)
        {
            return false;
        }

        await using var db = new TvScheduleContext(options);
        Programme? programme = await db.Programmes.FindAsync(id);
        if (programme == null)
        {
            programmeTree = null;
            return false;
        }

        // Prevent deletion while existing broadcasts reference the programme.
        bool scheduled = await db.Schedules.AnyAsync(s => s.ProgrammeId == id);
        if (scheduled)
        {
            throw new ArgumentException("This programme is in the schedule. Remove its broadcasts before deleting it.");
        }

        db.Programmes.Remove(programme);
        await db.SaveChangesAsync();

        if (programmeTree != null)
        {
            try
            {
                if (!programmeTree.DeleteProgramme(id))
                {
                    programmeTree = null;
                }
            }
            catch (Exception exception)
            {
                programmeTree = null;
                Debug.WriteLine(exception);
            }
        }

        return true;
    }

    // Update the loaded catalogue only after SQL has saved the record.
    private async Task ApplySavedProgrammeAsync(TvScheduleContext db, int id, bool isNewProgramme)
    {
        ProgrammeAvlTree? loadedTree = programmeTree;
        if (loadedTree == null)
        {
            return;
        }

        try
        {
            Programme? savedProgramme = await db.Programmes
                .AsNoTracking()
                .Include(p => p.Genre)
                .Include(p => p.Series)
                .FirstOrDefaultAsync(p => p.ProgrammeId == id);

            if (savedProgramme == null)
            {
                programmeTree = null;
                return;
            }

            bool success;
            if (isNewProgramme)
            {
                success = loadedTree.InsertProgramme(savedProgramme);
            }
            else
            {
                success = loadedTree.UpdateProgramme(id, savedProgramme);
            }

            if (!success)
            {
                programmeTree = null;
            }
        }
        catch (Exception exception)
        {
            // SQL has already committed, so discard the stale catalogue.
            programmeTree = null;
            Debug.WriteLine(exception);
        }
    }

    private static void ApplyChanges(Programme programme, Programme changes)
    {
        programme.Title = changes.Title;
        programme.Description = changes.Description;
        programme.AgeRating = changes.AgeRating;
        programme.GenreId = changes.GenreId;
        programme.SeriesId = changes.SeriesId;
        programme.EpisodeNumber = changes.EpisodeNumber;
        programme.SeasonNumber = changes.SeasonNumber;
        programme.BroadcastDate = changes.BroadcastDate;
    }

    private static async Task CheckParentsExistAsync(TvScheduleContext db, Programme programme)
    {
        bool genreExists = await db.Genres.AnyAsync(g => g.GenreId == programme.GenreId);
        if (!genreExists)
        {
            throw new ArgumentException("Genre not found.");
        }

        if (programme.SeriesId.HasValue)
        {
            bool seriesExists = await db.SeriesList.AnyAsync(s => s.SeriesId == programme.SeriesId.Value);
            if (!seriesExists)
            {
                throw new ArgumentException("Series not found.");
            }
        }
    }

    private static void Validate(Programme programme)
    {
        if (programme == null)
        {
            throw new ArgumentException("Programme is required.");
        }

        if (string.IsNullOrWhiteSpace(programme.Title))
        {
            throw new ArgumentException("Title cannot be empty.");
        }

        if (programme.Title.Length > 150)
        {
            throw new ArgumentException("Title cannot exceed 150 characters.");
        }

        if (programme.Description != null && programme.Description.Length > 500)
        {
            throw new ArgumentException("Description cannot exceed 500 characters.");
        }

        if (programme.AgeRating != null && programme.AgeRating.Length > 10)
        {
            throw new ArgumentException("Age rating cannot exceed 10 characters.");
        }

        if (programme.GenreId <= 0)
        {
            throw new ArgumentException("Choose a valid genre.");
        }

        if (programme.SeriesId.HasValue && programme.SeriesId.Value <= 0)
        {
            throw new ArgumentException("Choose a valid series.");
        }

        if (programme.EpisodeNumber.HasValue && programme.EpisodeNumber.Value <= 0)
        {
            throw new ArgumentException("Episode number must be 1 or more.");
        }

        if (programme.SeasonNumber.HasValue && programme.SeasonNumber.Value <= 0)
        {
            throw new ArgumentException("Season number must be 1 or more.");
        }

        if (programme.BroadcastDate == default)
        {
            throw new ArgumentException("Choose a valid broadcast date.");
        }
    }
}
