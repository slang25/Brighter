using System;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using InMemoryAws;
using Microsoft.Extensions.Time.Testing;
using Paramore.Brighter.DynamoDb.V4;
using Xunit;

namespace Paramore.Brighter.DynamoDB.V4.Tests.DynamoDbExtensions;

public class DynamoDbTableBuilderCreatingTableTests
{
    private static readonly TimeSpan s_tableCreationTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_step = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_realTimePerStep = TimeSpan.FromMilliseconds(20);

    [Fact]
    public async Task When_a_table_is_still_being_created_ensure_tables_ready_should_wait_on_its_time_provider_until_active()
    {
        //arrange
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var cloud = new InMemoryAwsCloud { TimeProvider = clock, DynamoDbTransitionDelay = s_tableCreationTime };
        using var client = cloud.CreateDynamoDbClient();
        var tableName = $"CreatingTable-{Guid.NewGuid():N}";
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
        await AdvanceAsync(clock, ready, s_tableCreationTime - s_step);
        var readyWhileCreating = ready.IsCompleted;
        await AdvanceAsync(clock, ready, TimeSpan.FromMinutes(1));

        //assert
        Assert.False(readyWhileCreating, "the table was still being created, so it was not ready");
        Assert.True(ready.IsCompleted, "the table was created, and the builder should have seen it on the clock it was given");
        await ready;
        var table = await client.DescribeTableAsync(tableName);
        Assert.Equal(TableStatus.ACTIVE, table.Table.TableStatus);
    }

    private static async Task AdvanceAsync(FakeTimeProvider clock, Task ready, TimeSpan time)
    {
        var end = clock.GetUtcNow() + time;
        while (!ready.IsCompleted && clock.GetUtcNow() < end)
        {
            clock.Advance(s_step);
            await Task.WhenAny(ready, Task.Delay(s_realTimePerStep));
        }
    }
}
