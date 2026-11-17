using AirCombat.Core.Air;

namespace AirCombat.Core.Ground;

/// <summary>
/// A generic mobile ground vehicle (truck, mobile launcher, command post, ...). It
/// inherits the base movement from <see cref="GroundUnit"/> (drive at max speed, turn
/// around at the map edge) and is a first-class dynamic object via <c>IEntity</c>.
/// Set <c>MaxSpeed</c> &gt; 0 in the object initializer to make it mobile.
/// </summary>
public sealed class GroundVehicle : GroundUnit
{
    public GroundVehicle(int id) : base(id) { }
}
