using SmartBus.Api.Data;
using SmartBus.Api.Services;

namespace SmartBus.Api.Tests;

public class RouteGeometryTests
{
    [Fact]
    public void Without_station_indices_every_point_is_a_station()
    {
        var r = new RouteGeometry([(42.60, 21.10), (42.61, 21.10), (42.62, 21.10)]);
        Assert.Equal(r.Cumulative, r.StationOffsets);
    }

    [Fact]
    public void Station_offsets_account_for_intermediate_waypoints()
    {
        // A -> (kthesë në lindje) -> B: rruga është më e gjatë se vija e drejtë A-B.
        (double, double)[] pts = [(42.60, 21.10), (42.60, 21.11), (42.61, 21.11)];
        var r = new RouteGeometry(pts, [0, 2]);

        var straight = Geo.Haversine(42.60, 21.10, 42.61, 21.11);
        Assert.Equal(0, r.StationOffsets[0]);
        Assert.Equal(r.Length, r.StationOffsets[1], 6);
        Assert.True(r.StationOffsets[1] > straight);
    }

    [Fact]
    public void Project_returns_distance_along_the_road_not_the_straight_line()
    {
        (double, double)[] pts = [(42.60, 21.10), (42.60, 21.11), (42.61, 21.11)];
        var r = new RouteGeometry(pts, [0, 2]);

        // Një pikë mbi kthesë duhet të projektohet te distanca e pikës së ndërmjetme.
        var s = r.Project(42.60, 21.11);
        Assert.Equal(r.Cumulative[1], s, 1);
    }

    [Fact]
    public void Embedded_waypoints_are_available_and_reversible()
    {
        var fwd = RouteWaypoints.Between("S01", "S22");
        var back = RouteWaypoints.Between("S22", "S01");

        Assert.NotEmpty(fwd);
        Assert.Equal(fwd.Reverse(), back);
    }

    [Fact]
    public void Unknown_station_pair_has_no_waypoints_so_it_stays_a_straight_line()
        => Assert.Empty(RouteWaypoints.Between("S01", "S18"));

    [Fact]
    public void Built_in_network_routes_follow_real_roads_and_keep_stations_in_order()
    {
        var snap = new NetworkSnapshot(PrishtinaNetwork.Stations, PrishtinaNetwork.Lines, "built-in");

        foreach (var line in snap.Lines.Values)
        {
            var route = snap.Routes[line.Id];
            Assert.Equal(line.StationIds.Count, route.StationOffsets.Count);
            Assert.True(route.Points.Count > line.StationIds.Count, $"Linja {line.Number} duhet të ketë pika rruge.");
            Assert.Equal(0, route.StationOffsets[0]);
            Assert.Equal(route.Length, route.StationOffsets[^1], 3);
            for (var i = 1; i < route.StationOffsets.Count; i++)
                Assert.True(route.StationOffsets[i] > route.StationOffsets[i - 1]);

            // Rruga reale nuk mund të jetë më e shkurtër se vija e drejtë mes stacioneve.
            var straight = 0.0;
            for (var i = 1; i < line.StationIds.Count; i++)
            {
                var a = snap.Stations[line.StationIds[i - 1]];
                var b = snap.Stations[line.StationIds[i]];
                straight += Geo.Haversine(a.Lat, a.Lng, b.Lat, b.Lng);
            }
            Assert.True(route.Length >= straight - 1);
            Assert.True(route.Length < straight * 3, $"Linja {line.Number}: rruga duket e pabesueshme.");
        }
    }
}
