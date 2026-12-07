using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class WaypointPathFinder : MonoBehaviour, IPathFinder
{
    [SerializeField] private MonoBehaviour registryBehaviour;
    private IWaypointRegistry registry;
    private List<INeighborConnector> connectors;
    private WaypointGraphMode graphMode = WaypointGraphMode.Generated;
    private StaticLevelPath staticLevelPath;

    public WaypointGraphMode GraphMode => graphMode;

    private void Awake()
    {
        registry = registryBehaviour as IWaypointRegistry;
        connectors = new List<INeighborConnector>
        {
            new AxisNeighborConnector(Axis.Horizontal, Bidirection.Both),
            new AxisNeighborConnector(Axis.Vertical, Bidirection.Forward,
                filter: wp => wp.type == WaypointType.LiftGoingUp),
            new AxisNeighborConnector(Axis.Vertical, Bidirection.Forward, invert: true,
                filter: wp => wp.type == WaypointType.LiftGoingDown)
        };
    }

    public List<RoomWaypoint> FindWorldPath(RoomWaypoint start, RoomWaypoint end)
    {
        if (start == null || end == null)
        {
            Debug.LogWarning("FindWorldPath called with a null waypoint.");
            return new List<RoomWaypoint>();
        }

        var queue = new Queue<RoomWaypoint>();
        var cameFrom = new Dictionary<RoomWaypoint, RoomWaypoint>();
        var visited = new HashSet<RoomWaypoint>();

        queue.Enqueue(start);
        visited.Add(start);
        cameFrom[start] = null;

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var neighbor in current.Neighbors)
            {
                if (visited.Contains(neighbor)) continue;
                if (neighbor != end && IsStartRoomWaypoint(neighbor)
                    && !CanTraverseEndpointStartRoom(current, neighbor, end))
                    continue;
                queue.Enqueue(neighbor);
                visited.Add(neighbor);
                cameFrom[neighbor] = current;
                if (neighbor == end)
                {
                    var path = new List<RoomWaypoint>();
                    for (var step = neighbor; step != null; step = cameFrom[step])
                        path.Add(step);
                    path.Reverse();
                    return path;
                }
            }
        }
        return new List<RoomWaypoint>();
    }

    private static bool IsStartRoomWaypoint(RoomWaypoint waypoint)
    {
        return waypoint != null
            && waypoint.parentRoom != null
            && waypoint.parentRoom.roomProperties != null
            && waypoint.parentRoom.roomProperties.usageType == UsageType.Start;
    }

    private static bool CanTraverseEndpointStartRoom(
        RoomWaypoint current,
        RoomWaypoint neighbor,
        RoomWaypoint end)
    {
        if (neighbor == null || neighbor.parentRoom == null)
            return false;

        bool leavingOriginStartRoom = IsStartRoomWaypoint(current)
            && ReferenceEquals(current.parentRoom, neighbor.parentRoom);
        bool enteringDestinationStartRoom = end != null
            && ReferenceEquals(end.parentRoom, neighbor.parentRoom);
        return leavingOriginStartRoom || enteringDestinationStartRoom;
    }

    /// <summary>
    /// True once the authored static path this graph was built from has been destroyed (level unloading):
    /// the graph must be left as it is and no new path requested.
    /// </summary>
    public bool IsStaticGraphTornDown =>
        graphMode == WaypointGraphMode.StaticExplicit
        && !ReferenceEquals(staticLevelPath, null)
        && staticLevelPath == null;

    public void BuildAllNeighbors(bool includeUnavailable = false)
    {
        // During a scene unload the StaticLevelPath can be destroyed before the robots and cubes that still
        // react to OnDisable: keep the last graph instead of clearing it and reporting a configuration error.
        if (IsStaticGraphTornDown)
            return;

        var allWaypoints = registry.GetAllWaypoints();
        foreach (var wp in allWaypoints)
            wp.Neighbors.Clear();

        if (graphMode == WaypointGraphMode.StaticExplicit)
        {
            BuildStaticNeighbors();
            return;
        }

        foreach (var connector in connectors)
            connector.Connect(allWaypoints, includeUnavailable);

        var groupingBase = includeUnavailable ? allWaypoints : registry.GetActiveWaypoints();
        var groups = groupingBase.GroupBy(wp => wp.parentRoom);
        foreach (var group in groups)
        {
            var waypoints = group.ToList();
            for (int i = 0; i < waypoints.Count; i++)
                for (int j = i + 1; j < waypoints.Count; j++)
                {
                    var wpA = waypoints[i];
                    var wpB = waypoints[j];
                    if (!wpA.Neighbors.Contains(wpB)) wpA.Neighbors.Add(wpB);
                    if (!wpB.Neighbors.Contains(wpA)) wpB.Neighbors.Add(wpA);
                }
        }
    }

    /// <summary>Chooses generated or explicitly-authored topology rebuilding.</summary>
    public void ConfigureGraph(WaypointGraphMode mode, StaticLevelPath authoredPath = null)
    {
        graphMode = mode;
        staticLevelPath = authoredPath;
    }

    private void BuildStaticNeighbors()
    {
        if (staticLevelPath == null)
        {
            Debug.LogError("StaticExplicit waypoint mode requires a StaticLevelPath.", this);
            return;
        }

        foreach (StaticWaypointConnection connection in staticLevelPath.GetDirectedConnections())
        {
            if (connection.From != null
                && connection.To != null
                && !connection.From.Neighbors.Contains(connection.To))
            {
                connection.From.Neighbors.Add(connection.To);
            }
        }
    }

}
