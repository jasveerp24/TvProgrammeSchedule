using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.WinForms.Forms;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class CatalogueCardLayoutTests
{
    [TestMethod]
    public void emptyAndSinglePageResultsStayOnFirstPage()
    {
        Assert.AreEqual(0, CatalogueCardLayout.lastPage(0));
        Assert.AreEqual(0, CatalogueCardLayout.lastPage(1));
        Assert.AreEqual(0, CatalogueCardLayout.lastPage(24));
    }

    [TestMethod]
    public void additionalRecordsCreatePagesWithoutAnExtraEmptyPage()
    {
        Assert.AreEqual(1, CatalogueCardLayout.lastPage(25));
        Assert.AreEqual(1, CatalogueCardLayout.lastPage(48));
        Assert.AreEqual(2, CatalogueCardLayout.lastPage(49));
        Assert.AreEqual(20, CatalogueCardLayout.lastPage(495));
    }

    [TestMethod]
    public void removingRecordsOrFilteringClampsCurrentPage()
    {
        Assert.AreEqual(0, CatalogueCardLayout.clampPage(20, 4));
        Assert.AreEqual(1, CatalogueCardLayout.clampPage(20, 48));
        Assert.AreEqual(0, CatalogueCardLayout.clampPage(3, 0));
        Assert.AreEqual(0, CatalogueCardLayout.clampPage(-1, 48));
        Assert.AreEqual(2, CatalogueCardLayout.clampPage(2, 100));
    }

    [TestMethod]
    public void adaptiveCardsFitAvailableWidth()
    {
        Assert.AreEqual(1, CatalogueCardLayout.columnCount(219));
        Assert.AreEqual(2, CatalogueCardLayout.columnCount(440));
        Assert.AreEqual(3, CatalogueCardLayout.columnCount(660));
        Assert.AreEqual(4, CatalogueCardLayout.columnCount(2000));
        foreach (int width in new int[] { 120, 219, 440, 650, 660, 900, 1600 })
        {
            int columns = CatalogueCardLayout.columnCount(width);
            int cardWidth = CatalogueCardLayout.cardWidth(width);
            Assert.IsTrue((cardWidth + 8) * columns <= width);
        }
    }

    [TestMethod]
    public void artworkUsesLandscapeRatioAndMinimumHeight()
    {
        Assert.AreEqual(180, CatalogueCardLayout.imageHeight(320));
        Assert.AreEqual(270, CatalogueCardLayout.imageHeight(480));
        Assert.AreEqual(48, CatalogueCardLayout.imageHeight(20));
    }

    [TestMethod]
    public void missingDescriptionsUseReadableFallback()
    {
        Assert.AreEqual("No description available.", CatalogueCardLayout.descriptionText(null));
        Assert.AreEqual("No description available.", CatalogueCardLayout.descriptionText("   "));
        Assert.AreEqual("A documentary about wildlife.", CatalogueCardLayout.descriptionText("A documentary about wildlife."));
    }
}
