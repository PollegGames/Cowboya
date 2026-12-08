using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;

public class RoomLiftPerFloorProcessorTests
{
    [Test]
    public void ProcessCells_LinksEveryFloorWithoutReplacingPOIs()
    {
        var grid = new Dictionary<Vector2, Cell>();

        var existingPath = new Cell(new Vector2(0, 0), UsageType.PathToPOI);
        grid[existingPath.position] = existingPath;

        var blocked = new Cell(new Vector2(0, 1), UsageType.Blocked);
        var poi = new Cell(new Vector2(1, 1), UsageType.POI);
        var work = new Cell(new Vector2(2, 1), UsageType.Work);
        grid[blocked.position] = blocked;
        grid[poi.position] = poi;
        grid[work.position] = work;

        var poi2 = new Cell(new Vector2(0, 2), UsageType.POI);
        var work2 = new Cell(new Vector2(1, 2), UsageType.Work);
        var work2b = new Cell(new Vector2(2, 2), UsageType.Work);
        grid[poi2.position] = poi2;
        grid[work2.position] = work2;
        grid[work2b.position] = work2b;

        var work3 = new Cell(new Vector2(0, 3), UsageType.Work);
        var work4 = new Cell(new Vector2(2, 3), UsageType.Work);
        grid[work3.position] = work3;
        grid[work4.position] = work4;

        var processor = new RoomLiftPerFloorProcessor(3, 4);
        processor.ProcessCells(grid);

        // Floors 0-1: the lift on (0,0) gets its counterpart above it.
        Assert.AreEqual(UsageType.PathToPOI, existingPath.cellProperties.usageType);
        Assert.AreEqual(UsageType.PathToPOI, blocked.cellProperties.usageType);

        // Floors 1-2: (0,2) is a POI, so a fresh pair is made on the free column x = 2.
        Assert.AreEqual(UsageType.POI, poi.cellProperties.usageType);
        Assert.AreEqual(UsageType.POI, poi2.cellProperties.usageType);
        Assert.AreEqual(UsageType.PathToPOI, work.cellProperties.usageType);
        Assert.AreEqual(UsageType.PathToPOI, work2b.cellProperties.usageType);
        Assert.AreEqual(UsageType.Work, work2.cellProperties.usageType);

        // Floors 2-3: aligned above the lift on (2,2).
        Assert.AreEqual(UsageType.PathToPOI, work4.cellProperties.usageType);
        Assert.AreEqual(UsageType.Work, work3.cellProperties.usageType);
    }
}
