using System;
using Amazon.DynamoDBv2;

namespace Paramore.Brighter.DynamoDB.V4.Tests;

public static class Const
{
    // Integration tests allow for emulator latency; deadline semantics use a fake clock separately.
    public const int OUTBOX_TIMEOUT_IN_MILLISECONDS = 10_000;

    static Const()
    {
        Environment.SetEnvironmentVariable("AWS_ENABLE_ENDPOINT_DISCOVERY", "false");

        DynamoDbClient = DynamoDbTestEnvironment.CreateClient();
    }
    
    public static AmazonDynamoDBClient DynamoDbClient { get; }
}
