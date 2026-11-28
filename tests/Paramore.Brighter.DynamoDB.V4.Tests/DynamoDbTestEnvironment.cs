using System;
using Amazon.DynamoDBv2;
using Amazon.Runtime;
using InMemoryAws;

namespace Paramore.Brighter.DynamoDB.V4.Tests;

/// <summary>
/// Where the DynamoDB tests send their requests. By default that is DynamoDB Local at <c>http://localhost:8000</c>;
/// with <c>BRIGHTER_AWS_IN_MEMORY=true</c> it is one <see cref="InMemoryAwsCloud"/> shared by the whole test run, so
/// no request leaves the process.
/// </summary>
internal static class DynamoDbTestEnvironment
{
    public static bool IsInMemory { get; } = IsSet(Environment.GetEnvironmentVariable("BRIGHTER_AWS_IN_MEMORY"));

    public static InMemoryAwsCloud Cloud { get; } = new();

    public static AmazonDynamoDBClient CreateClient() =>
        IsInMemory
            ? Cloud.CreateDynamoDbClient()
            : new AmazonDynamoDBClient(
                new BasicAWSCredentials("FakeAccessKey", "FakeSecretKey"),
                new AmazonDynamoDBConfig { ServiceURL = "http://localhost:8000" });

    private static bool IsSet(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";
}
