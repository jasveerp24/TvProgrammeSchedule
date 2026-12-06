using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.WinForms.Forms;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class catalogueCardLayoutTests
{
    [TestMethod]
    public void emptyAndSinglePageResultsStayOnFirstPage()
    {
        Assert.AreEqual(0, catalogueCardLayout.lastPage(0));
        Assert.AreEqual(0, catalogueCardLayout.lastPage(1));
        Assert.AreEqual(0, catalogueCardLayout.lastPage(24));
    }

    [TestMethod]
    public void additionalRecordsCreatePagesWithoutAnExtraEmptyPage()
    {
        Assert.AreEqual(1, catalogueCardLayout.lastPage(25));
        Assert.AreEqual(1, catalogueCardLayout.lastPage(48));
        Assert.AreEqual(2, catalogueCardLayout.lastPage(49));
        Assert.AreEqual(20, catalogueCardLayout.lastPage(495));
    }

    [TestMethod]
    public void removingRecordsOrFilteringClampsCurrentPage()
    {
        Assert.AreEqual(0, catalogueCardLayout.clampPage(20, 4));
        Assert.AreEqual(1, catalogueCardLayout.clampPage(20, 48));
        Assert.AreEqual(0, catalogueCardLayout.clampPage(3, 0));
        Assert.AreEqual(0, catalogueCardLayout.clampPage(-1, 48));
        Assert.AreEqual(2, catalogueCardLayout.clampPage(2, 100));
    }

    [TestMethod]
    public void adaptiveCardsFitAvailableWidth()
    {
        Assert.AreEqual(1, catalogueCardLayout.columnCount(219));
        Assert.AreEqual(2, catalogueCardLayout.columnCount(440));
        Assert.AreEqual(3, catalogueCardLayout.columnCount(660));
        Assert.AreEqual(4, catalogueCardLayout.columnCount(2000));
        foreach (int width in new int[] { 120, 219, 440, 650, 660, 900, 1600 })
        {
            int columns = catalogueCardLayout.columnCount(width);
            int cardWidth = catalogueCardLayout.cardWidth(width);
            Assert.IsTrue((cardWidth + 8) * columns <= width);
        }
    }

    [TestMethod]
    public void artworkUsesLandscapeRatioAndMinimumHeight()
    {
        Assert.AreEqual(180, catalogueCardLayout.imageHeight(320));
        Assert.AreEqual(270, catalogueCardLayout.imageHeight(480));
        Assert.AreEqual(48, catalogueCardLayout.imageHeight(20));
    }

    [TestMethod]
    public void missingDescriptionsUseReadableFallback()
    {
        Assert.AreEqual("No description available.", catalogueCardLayout.descriptionText(null));
        Assert.AreEqual("No description available.", catalogueCardLayout.descriptionText("   "));
        Assert.AreEqual("A documentary about wildlife.", catalogueCardLayout.descriptionText("A documentary about wildlife."));
    }
}
