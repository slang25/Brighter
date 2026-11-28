using System;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using InMemoryAws;
using Microsoft.Extensions.Time.Testing;
using Paramore.Brighter.DynamoDb.V4;
using Xunit;

namespace Paramore.Brighter.DynamoDB.V4.Tests.DynamoDbExtensions;

public class DynamoDbTableBuilderActiveTableTests
{
    private static readonly TimeSpan s_longerThanAnyWaitForAnActiveTable = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task When_tables_are_already_active_ensure_tables_ready_should_return_without_waiting()
    {
        //arrange
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var cloud = new InMemoryAwsCloud { TimeProvider = clock };
        using var client = cloud.CreateDynamoDbClient();
        var tableName = $"ActiveTable-{Guid.NewGuid():N}";
        await client.CreateTableAsync(new CreateTableRequest
        {
            TableName = tableName,
            KeySchema = [new KeySchemaElement("Id", KeyType.HASH)],
            AttributeDefinitions = [new AttributeDefinition("Id", ScalarAttributeType.S)],
            BillingMode = BillingMode.PAY_PER_REQUEST
        });

        var builder = new DynamoDbTableBuilder(client, clock);

        //act
        var ready = builder.EnsureTablesReady([tableName], TableStatus.ACTIVE);

        //assert
        await ready.WaitAsync(s_longerThanAnyWaitForAnActiveTable);
    }
}
