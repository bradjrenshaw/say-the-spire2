using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;
using SayTheSpire2.Buffers;
using SayTheSpire2.Help;
using SayTheSpire2.Input;
using SayTheSpire2.Localization;
using SayTheSpire2.Speech;
using SayTheSpire2.UI.Screens;

namespace SayTheSpire2.Map;

public class MapScreen : Screen
{
    public static MapScreen? Current { get; private set; }

    private readonly MapHandler _handler = new();
    private readonly PointOfInterestBuffer _pointOfInterestBuffer;
    private TreeMapViewer? _viewer;
    private MapPoint? _startPoint;

    // View-only maps (opened from the top bar / M key in combat & other rooms)
    // have no selectable nodes, so the game leaves focus on the underlying
    // room control. There the buffer keys should always browse the map.
    // Interactive maps (room transitions) put focus on a selectable node, and
    // moving focus to a non-node control like the top bar should restore
    // normal buffer behavior.
    private readonly bool _isViewOnly;

    public MapScreen(MapPoint? startPoint, bool isViewOnly = false)
    {
        _isViewOnly = isViewOnly;
        _startPoint = startPoint;
        _pointOfInterestBuffer = new PointOfInterestBuffer(_handler, GetCurrentMapPoint, GetAnchorMapPoint);

        // Claim the Ctrl+Arrow actions — on the map these become navigation
        // instead of buffer controls. Gated on ShouldHandleMapBuffers so they
        // only drive the map when a map node is focused or nothing is focused
        // (view-only map from combat); when focus is on a non-map control like
        // the top bar, the claim falls through to DefaultScreen and the buffers
        // behave normally. Not propagated, so DefaultScreen won't see them while
        // the map is actually handling them.
        ClaimAction("buffer_next_item", focusedOnly: true, condition: ShouldHandleMapBuffers); // Ctrl+Up -> forward (toward boss)
        ClaimAction("buffer_prev_item", focusedOnly: true, condition: ShouldHandleMapBuffers); // Ctrl+Down -> backward (toward start)
        ClaimAction("buffer_next", focusedOnly: true, condition: ShouldHandleMapBuffers);      // Ctrl+Right -> next branch
        ClaimAction("buffer_prev", focusedOnly: true, condition: ShouldHandleMapBuffers);      // Ctrl+Left -> prev branch
        ClaimAction("map_poi_prev");
        ClaimAction("map_poi_next");
        ClaimAction("map_poi_toggle_mode");
        ClaimAction("map_toggle_current_marker");
        ClaimAction("map_clear_all_markers");
        ClaimAction("map_route_summary");
    }

    public override void OnPush()
    {
        if (!_handler.Build())
        {
            Log.Error("[AccessibilityMod] MapScreen: Failed to build map graph");
            return;
        }

        // Set Current after Build succeeds — a failed build leaves _handler /
        // _viewer in a half-state, and other code reading MapScreen.Current
        // would crash chasing those.
        Current = this;

        _viewer = new TreeMapViewer(_handler);

        if (_startPoint != null)
        {
            var startNode = _handler.GetNode(_startPoint);
            if (startNode != null)
            {
                _viewer.SetStartNode(startNode);
                _pointOfInterestBuffer.SetSelection(startNode.Point);

                if (Settings.ModSettings.GetValue<bool>("map.announce_current_on_open"))
                {
                    SpeechManager.Output(Message.Localized("map_nav", "NAV.CURRENT_LOCATION", new
                    {
                        type = startNode.GetDisplayName(),
                        coordinates = startNode.GetCoordinates()
                    }));
                }

                _viewer.MoveForward();
            }
        }

        Log.Info("[AccessibilityMod] MapScreen pushed, viewer ready");
    }

    public override void OnPop()
    {
        _viewer = null;
        if (Current == this) Current = null;
        Log.Info("[AccessibilityMod] MapScreen popped");
    }

    public void UpdateStartPoint(MapPoint point)
    {
        _startPoint = point;
        if (_viewer != null)
        {
            var node = _handler.GetNode(point);
            if (node != null)
            {
                _viewer.SetStartNode(node);
                _pointOfInterestBuffer.SetSelection(node.Point);
            }
        }
    }

    public override List<HelpMessage> GetHelpMessages() => new()
    {
        new TextHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_NAV", "Map navigation uses buffer controls (Ctrl+directional keys by default). Buffer controls are remapped on this screen."), exclusive: true),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_FORWARD", "Move Forward (toward boss)"), "buffer_next_item"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_BACKWARD", "Move Backward (toward start)"), "buffer_prev_item"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_NEXT_BRANCH", "Next Branch"), "buffer_next"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_PREV_BRANCH", "Previous Branch"), "buffer_prev"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_NEXT_POI", "Next Point of Interest"), "map_poi_next"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_PREV_POI", "Previous Point of Interest"), "map_poi_prev"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_TOGGLE_POI_MODE", "Toggle POI Mode (Reachable / All)"), "map_poi_toggle_mode"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_TOGGLE_MARKER", "Toggle Marker on Current Node"), "map_toggle_current_marker"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "HELP.MAP_CLEAR_MARKERS", "Clear All Markers"), "map_clear_all_markers"),
        new ControlHelpMessage(LocalizationManager.GetOrDefault("ui", "INPUT.MAP_ROUTE_SUMMARY", "Route Summary"), "map_route_summary"),
    };

    public Message? DescribePoint(MapPoint point, bool includeChoicePrefix = true)
    {
        var node = _handler.GetNode(point);
        if (node == null)
            return null;

        return MapNodeAnnouncementFormatter.DescribeNode(node, _handler, includeChoicePrefix: includeChoicePrefix,
            travelOrigin: _handler.CurrentNode);
    }

    /// <summary>
    /// Structured view of a point for the announcement pipeline (ProxyMapPoint's
    /// focus-string composition). Non-focus callers should use DescribePoint.
    /// </summary>
    public MapNodeView? BuildPointView(MapPoint point)
    {
        var node = _handler.GetNode(point);
        if (node == null)
            return null;

        return MapNodeAnnouncementFormatter.BuildView(node, _handler, travelOrigin: _handler.CurrentNode);
    }

    public override bool OnActionJustPressed(InputAction action)
    {
        if (_viewer == null) return false;

        var handled = false;
        Message? result = action.Key switch
        {
            "buffer_next_item" => _viewer.MoveForward(),   // Ctrl+Up
            "buffer_prev_item" => _viewer.MoveBackward(),  // Ctrl+Down
            "buffer_next" => _viewer.NextBranch(),          // Ctrl+Right
            "buffer_prev" => _viewer.PreviousBranch(),      // Ctrl+Left
            "map_poi_prev" => TryMovePoi(previous: true, _viewer),
            "map_poi_next" => TryMovePoi(previous: false, _viewer),
            "map_poi_toggle_mode" => TryTogglePoiMode(_viewer),
            "map_toggle_current_marker" => TryToggleCurrentMarker(_viewer),
            "map_clear_all_markers" => TryClearAllMarkers(),
            "map_route_summary" => RouteSummary(_viewer),
            _ => null,
        };

        if (action.Key is "map_poi_prev" or "map_poi_next" or "map_poi_toggle_mode"
            or "map_toggle_current_marker" or "map_clear_all_markers" or "map_route_summary")
            handled = true;

        if (result != null)
        {
            SyncPoiSelectionToViewer();
            SpeechManager.Output(result);
            return true;
        }

        return handled;
    }

    /// <summary>
    /// Whether the map screen should consume the buffer (Ctrl+arrow) keys for
    /// map navigation. A view-only map (opened from the top bar / M key) has no
    /// selectable nodes and the game keeps focus on the underlying room
    /// control, so always browse the map there. On an interactive map, drive
    /// the map only while a map node is focused; if focus is on a non-map
    /// control like the top bar, fall through so the buffers work normally.
    /// </summary>
    private bool ShouldHandleMapBuffers()
    {
        if (_isViewOnly) return true;

        var focused = NRun.Instance?.GetViewport()?.GuiGetFocusOwner();
        for (Node? node = focused; node != null; node = node.GetParent())
        {
            if (node is NMapPoint) return true;
        }
        return false;
    }

    /// <summary>
    /// The node the party is on. Acts after the first open on the map before
    /// any node has been entered, so the game has no current point there; the
    /// act's starting node (the only one that can be picked) stands in for it.
    /// </summary>
    private static MapPoint? GetCurrentMapPoint()
    {
        try
        {
            var runState = RunManager.Instance.DebugOnlyGetState();
            return runState?.CurrentMapPoint ?? runState?.Map.StartingMapPoint;
        }
        catch (System.Exception e)
        {
            Log.Error($"[AccessibilityMod] MapScreen: current map point access failed: {e.Message}");
            return null;
        }
    }

    private MapPoint? GetAnchorMapPoint()
    {
        return _viewer?.CurrentNode?.Point ?? _startPoint ?? GetCurrentMapPoint();
    }

    private void SyncPoiSelectionToViewer()
    {
        _pointOfInterestBuffer.SetSelection(_viewer?.CurrentNode?.Point);
    }

    private Message? TryMovePoi(bool previous, TreeMapViewer viewer)
    {
        var moved = previous
            ? _pointOfInterestBuffer.MovePrevious()
            : _pointOfInterestBuffer.MoveNext();
        if (!moved)
            return null;

        var node = _pointOfInterestBuffer.SelectedNode;
        return node == null ? null : viewer.JumpToNode(node);
    }

    private Message TryTogglePoiMode(TreeMapViewer viewer)
    {
        var modeLabel = Message.Raw(_pointOfInterestBuffer.ToggleMode());
        var node = _pointOfInterestBuffer.SelectedNode;
        if (node == null)
            return modeLabel;

        var announcement = viewer.JumpToNode(node);
        return announcement == null ? modeLabel : Message.Join(", ", modeLabel, announcement);
    }

    private static Message? TryToggleCurrentMarker(TreeMapViewer viewer)
    {
        var node = viewer.CurrentNode;
        if (node == null)
            return null;

        if (MapMarkerState.IsMarked(node.Point))
            MapMarkerState.Clear(node.Point);
        else
            MapMarkerState.Mark(node.Point);

        return viewer.JumpToNode(node);
    }

    private static Message TryClearAllMarkers()
    {
        MapMarkerState.ClearAll();
        return Message.Localized("ui", "MAP_MARKERS.CLEARED_ALL");
    }

    /// <summary>
    /// Announce order for the route summary; Boss is omitted because every
    /// route ends there. Any MapPointType the game adds later is appended
    /// after these in enum order by <see cref="SummaryTypes"/>.
    /// </summary>
    private static readonly MapPointType[] SummaryTypeOrder =
    {
        MapPointType.Elite, MapPointType.Shop, MapPointType.RestSite,
        MapPointType.Unknown, MapPointType.Monster, MapPointType.Treasure,
        MapPointType.Ancient,
    };

    private static MapPointType[]? _summaryTypes;
    private static MapPointType[] SummaryTypes
    {
        get
        {
            if (_summaryTypes != null) return _summaryTypes;
            var order = new List<MapPointType>(SummaryTypeOrder);
            foreach (MapPointType type in System.Enum.GetValues(typeof(MapPointType)))
            {
                if (type != MapPointType.Boss && !order.Contains(type))
                    order.Add(type);
            }
            _summaryTypes = order.ToArray();
            return _summaryTypes;
        }
    }

    /// <summary>
    /// Speaks the per-room-type range across all routes from the review
    /// cursor onward: for each type, the fewest and the most rooms of that
    /// type any single path from here to the end of the act can contain,
    /// counting the focused node itself. Reads like "Monster 5 to 8, Elite 1
    /// to 3"; exact counts collapse to "Monster 6".
    /// </summary>
    private static Message? RouteSummary(TreeMapViewer viewer)
    {
        var current = viewer.CurrentNode;
        if (current == null)
            return null;

        var memo = new Dictionary<MapNode, Dictionary<MapPointType, (int Min, int Max)>>();
        var counts = new Dictionary<MapPointType, (int Min, int Max)>(ForwardRouteCounts(current, memo));

        // Count the focused node itself — every route from here includes it.
        counts.TryGetValue(current.PointType, out var currentRange);
        counts[current.PointType] = (currentRange.Min + 1, currentRange.Max + 1);

        var parts = new List<Message>();
        foreach (var type in SummaryTypes)
        {
            if (!counts.TryGetValue(type, out var range) || range.Max == 0)
                continue;
            var name = MapNode.GetPointTypeName(type);
            parts.Add(range.Min == range.Max
                ? Message.Localized("map_nav", "ROUTES.TYPE_EXACT", new { type = name, count = range.Min })
                : Message.Localized("map_nav", "ROUTES.TYPE_RANGE", new { type = name, min = range.Min, max = range.Max }));
        }

        if (parts.Count == 0)
            return Message.Localized("map_nav", "ROUTES.NONE");
        return Message.Join(", ", parts.ToArray());
    }

    /// <summary>
    /// Dynamic programming over the map DAG: min/max count of each room type
    /// on any path from <paramref name="node"/> (exclusive) to a terminal
    /// node. Types absent from the result have (0, 0).
    /// </summary>
    private static Dictionary<MapPointType, (int Min, int Max)> ForwardRouteCounts(
        MapNode node,
        Dictionary<MapNode, Dictionary<MapPointType, (int Min, int Max)>> memo)
    {
        if (memo.TryGetValue(node, out var cached))
            return cached;

        var result = new Dictionary<MapPointType, (int Min, int Max)>();
        if (node.ForwardEdges.Count > 0)
        {
            foreach (var type in SummaryTypes)
            {
                int min = int.MaxValue, max = int.MinValue;
                foreach (var edge in node.ForwardEdges)
                {
                    var child = ForwardRouteCounts(edge.To, memo);
                    child.TryGetValue(type, out var childRange);
                    int own = edge.To.PointType == type ? 1 : 0;
                    min = System.Math.Min(min, childRange.Min + own);
                    max = System.Math.Max(max, childRange.Max + own);
                }
                if (max > 0)
                    result[type] = (min, max);
            }
        }
        memo[node] = result;
        return result;
    }
}
