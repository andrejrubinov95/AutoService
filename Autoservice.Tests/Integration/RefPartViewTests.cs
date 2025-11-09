using System.Threading.Tasks;
using Dapper;
using NUnit.Framework;

namespace Autoservice.Tests
{
    [TestFixture]
    public class RefPartViewTests : TestBase
    {
        [Test]
        public async Task Part_View_Exposes_PartName_Alias()
        {
            var sql = @"SELECT ""Name"", ""PartName"" FROM ref.""Part"" LIMIT 1";
            var row = await Db.WithApp(c => c.QueryFirstOrDefaultAsync(sql));
            Assert.That(row, Is.Not.Null, "ref.Part должен возвращать хотя бы одну строку");
            Assert.That((string)row.Name, Is.EqualTo((string)row.PartName),
                "Алиас PartName должен дублировать Name");
        }
    }
}
