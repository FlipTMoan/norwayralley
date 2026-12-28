using NUnit.Framework;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>The number of a face's row in the vertex' two spare bytes (World/HouseFaces): each comes back as the graphics card reads it.</summary>
    public class HouseFacesTests
    {
        [Test]
        public void EveryRowNumberComesBack()
        {
            for (int row = 0; row < HouseFaces.Most; row++)
            {
                float w = System.Math.Max((sbyte)HouseFaces.Low(row) / 127f, -1f), a = HouseFaces.High(row) / 255f;   // SNorm8 and UNorm8
                Assert.AreEqual(row, HouseFaces.Row(w, a));
            }
        }
    }
}
