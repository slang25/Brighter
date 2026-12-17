#region Licence

/* The MIT License (MIT)
Copyright © 2026 Stuart Lang

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE. */

#endregion

using Paramore.Brighter.Observability;
using Xunit;

namespace Paramore.Brighter.Core.Tests.Observability;

public class DbSystemNameTests
{
    // The db.system values of the OpenTelemetry semantic conventions: backends group and filter spans by them
    [Theory]
    [InlineData(DbSystem.AdaBas, "adabas")]
    [InlineData(DbSystem.Brighter, "brighter")]
    [InlineData(DbSystem.Cache, "cache")]
    [InlineData(DbSystem.Cassandra, "cassandra")]
    [InlineData(DbSystem.Clickhouse, "clickhouse")]
    [InlineData(DbSystem.Cloudscape, "cloudscape")]
    [InlineData(DbSystem.Cockroachdb, "cockroachdb")]
    [InlineData(DbSystem.Coldfusion, "coldfusion")]
    [InlineData(DbSystem.Cosmosdb, "cosmosdb")]
    [InlineData(DbSystem.Couchbase, "couchbase")]
    [InlineData(DbSystem.Couchdb, "couchdb")]
    [InlineData(DbSystem.Db2, "db2")]
    [InlineData(DbSystem.Derby, "derby")]
    [InlineData(DbSystem.Dynamodb, "dynamodb")]
    [InlineData(DbSystem.Edb, "edb")]
    [InlineData(DbSystem.Elasticsearch, "elasticsearch")]
    [InlineData(DbSystem.FileMaker, "filemaker")]
    [InlineData(DbSystem.Firebird, "firebird")]
    [InlineData(DbSystem.Firestore, "firestore")]
    [InlineData(DbSystem.FirstSql, "firstsql")]
    [InlineData(DbSystem.Geode, "geode")]
    [InlineData(DbSystem.H2, "h2")]
    [InlineData(DbSystem.HanaDb, "hanadb")]
    [InlineData(DbSystem.Hbase, "hbase")]
    [InlineData(DbSystem.Hive, "hive")]
    [InlineData(DbSystem.Hsqldb, "hsqldb")]
    [InlineData(DbSystem.Informix, "informix")]
    [InlineData(DbSystem.Ingres, "ingres")]
    [InlineData(DbSystem.InstantDb, "instantdb")]
    [InlineData(DbSystem.Interbase, "interbase")]
    [InlineData(DbSystem.Mariadb, "mariadb")]
    [InlineData(DbSystem.MaxDb, "maxdb")]
    [InlineData(DbSystem.Memcached, "memcached")]
    [InlineData(DbSystem.Mongodb, "mongodb")]
    [InlineData(DbSystem.MsSql, "mssql")]
    [InlineData(DbSystem.MsSqlCompact, "mssqlcompact")]
    [InlineData(DbSystem.MySql, "mysql")]
    [InlineData(DbSystem.Neo4J, "neo4j")]
    [InlineData(DbSystem.Netezza, "netezza")]
    [InlineData(DbSystem.OpenSearch, "opensearch")]
    [InlineData(DbSystem.Oracle, "oracle")]
    [InlineData(DbSystem.OtherSql, "other_sql")]
    [InlineData(DbSystem.Pervasive, "pervasive")]
    [InlineData(DbSystem.PointBase, "pointbase")]
    [InlineData(DbSystem.Postgresql, "postgresql")]
    [InlineData(DbSystem.Progress, "progress")]
    [InlineData(DbSystem.Redis, "redis")]
    [InlineData(DbSystem.Redshift, "redshift")]
    [InlineData(DbSystem.Spanner, "spanner")]
    [InlineData(DbSystem.Sqlite, "sqlite")]
    [InlineData(DbSystem.Sybase, "sybase")]
    [InlineData(DbSystem.Teradata, "teradata")]
    [InlineData(DbSystem.Trino, "trino")]
    [InlineData(DbSystem.Vertica, "vertica")]
    public void When_naming_a_database_system_should_use_its_semantic_convention_name(DbSystem dbSystem, string name)
    {
        //Act
        var dbName = dbSystem.ToDbName();

        //Assert
        Assert.Equal(name, dbName);
    }
}
