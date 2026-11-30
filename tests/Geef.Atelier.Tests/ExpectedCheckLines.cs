using Geef.Atelier.Application.Orders;

namespace Geef.Atelier.Tests;

/// <summary>The fact-check lines of a result as a whole, put together from the parts of <see cref="OrderCheckLines"/>.</summary>
internal static class ExpectedCheckLines
{
    public const string FactsChecked = OrderCheckLines.FactsComparedLead + OrderCheckLines.FactsNothingFound;
    public const string FactsOpenPointsFormat = OrderCheckLines.FactsComparedLead + OrderCheckLines.FactsOpenFormat;
    public const string FactsOpenPointOne = OrderCheckLines.FactsComparedLead + OrderCheckLines.FactsOpenOne;
    public const string FactsCheckedNoFiles = OrderCheckLines.FactsComparedLeadNoFiles + OrderCheckLines.FactsNothingFound;
    public const string FactsOpenPointOneNoFiles = OrderCheckLines.FactsComparedLeadNoFiles + OrderCheckLines.FactsOpenOne;
}
