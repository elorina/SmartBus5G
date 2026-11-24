using SmartBus.Api.Services;

namespace SmartBus.Api.Tests;

public class GeoTests
{
    [Fact]
    public void Haversine_of_the_same_point_is_zero()
        => Assert.Equal(0, Geo.Haversine(42.6629, 21.1655, 42.6629, 21.1655), 6);

    [Fact]
    public void Haversine_one_degree_of_latitude_is_about_111_km()
        => Assert.InRange(Geo.Haversine(42, 21, 43, 21), 111_000, 111_400);

    [Fact]
    public void Haversine_is_symmetric()
    {
        var ab = Geo.Haversine(42.6629, 21.1655, 42.6575, 21.173);
        var ba = Geo.Haversine(42.6575, 21.173, 42.6629, 21.1655);
        Assert.Equal(ab, ba, 6);
    }

    [Theory]
    [InlineData(0, 1, 0)]     // veri
    [InlineData(1, 0, 90)]    // lindje
    [InlineData(0, -1, 180)]  // jug
    [InlineData(-1, 0, 270)]  // perëndim
    public void Bearing_points_in_cardinal_directions(double dLng, double dLat, double expected)
        => Assert.Equal(expected, Geo.Bearing(0, 0, dLat, dLng), 3);
}
