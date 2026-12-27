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

namespace Paramore.Brighter.Core.Tests.Observability;

public class DbSystemNameTests
{
    // The db.system values of the OpenTelemetry semantic conventions: backends group and filter spans by them
    [Test]
    [Arguments(DbSystem.AdaBas, "adabas")]
    [Arguments(DbSystem.Brighter, "brighter")]
    [Arguments(DbSystem.Cache, "cache")]
    [Arguments(DbSystem.Cassandra, "cassandra")]
    [Arguments(DbSystem.Clickhouse, "clickhouse")]
    [Arguments(DbSystem.Cloudscape, "cloudscape")]
    [Arguments(DbSystem.Cockroachdb, "cockroachdb")]
    [Arguments(DbSystem.Coldfusion, "coldfusion")]
    [Arguments(DbSystem.Cosmosdb, "cosmosdb")]
    [Arguments(DbSystem.Couchbase, "couchbase")]
    [Arguments(DbSystem.Couchdb, "couchdb")]
    [Arguments(DbSystem.Db2, "db2")]
    [Arguments(DbSystem.Derby, "derby")]
    [Arguments(DbSystem.Dynamodb, "dynamodb")]
    [Arguments(DbSystem.Edb, "edb")]
    [Arguments(DbSystem.Elasticsearch, "elasticsearch")]
    [Arguments(DbSystem.FileMaker, "filemaker")]
    [Arguments(DbSystem.Firebird, "firebird")]
    [Arguments(DbSystem.Firestore, "firestore")]
    [Arguments(DbSystem.FirstSql, "firstsql")]
    [Arguments(DbSystem.Geode, "geode")]
    [Arguments(DbSystem.H2, "h2")]
    [Arguments(DbSystem.HanaDb, "hanadb")]
    [Arguments(DbSystem.Hbase, "hbase")]
    [Arguments(DbSystem.Hive, "hive")]
    [Arguments(DbSystem.Hsqldb, "hsqldb")]
    [Arguments(DbSystem.Informix, "informix")]
    [Arguments(DbSystem.Ingres, "ingres")]
    [Arguments(DbSystem.InstantDb, "instantdb")]
    [Arguments(DbSystem.Interbase, "interbase")]
    [Arguments(DbSystem.Mariadb, "mariadb")]
    [Arguments(DbSystem.MaxDb, "maxdb")]
    [Arguments(DbSystem.Memcached, "memcached")]
    [Arguments(DbSystem.Mongodb, "mongodb")]
    [Arguments(DbSystem.MsSql, "mssql")]
    [Arguments(DbSystem.MsSqlCompact, "mssqlcompact")]
    [Arguments(DbSystem.MySql, "mysql")]
    [Arguments(DbSystem.Neo4J, "neo4j")]
    [Arguments(DbSystem.Netezza, "netezza")]
    [Arguments(DbSystem.OpenSearch, "opensearch")]
    [Arguments(DbSystem.Oracle, "oracle")]
    [Arguments(DbSystem.OtherSql, "other_sql")]
    [Arguments(DbSystem.Pervasive, "pervasive")]
    [Arguments(DbSystem.PointBase, "pointbase")]
    [Arguments(DbSystem.Postgresql, "postgresql")]
    [Arguments(DbSystem.Progress, "progress")]
    [Arguments(DbSystem.Redis, "redis")]
    [Arguments(DbSystem.Redshift, "redshift")]
    [Arguments(DbSystem.Spanner, "spanner")]
    [Arguments(DbSystem.Sqlite, "sqlite")]
    [Arguments(DbSystem.Sybase, "sybase")]
    [Arguments(DbSystem.Teradata, "teradata")]
    [Arguments(DbSystem.Trino, "trino")]
    [Arguments(DbSystem.Vertica, "vertica")]
    public async Task When_naming_a_database_system_should_use_its_semantic_convention_name(DbSystem dbSystem, string name)
    {
        //Act
        var dbName = dbSystem.ToDbName();

        //Assert
        await Assert.That(dbName).IsEqualTo(name);
    }
}
