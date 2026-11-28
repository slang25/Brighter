using System;
using System.Net.Http;
using System.Threading;
using Amazon.DynamoDBv2;
using Amazon.Runtime;
using InMemoryAws;
using InMemoryAws.Http;

namespace Paramore.Brighter.DynamoDB.Tests;

/// <summary>
/// Where the DynamoDB tests send their requests. By default that is DynamoDB Local at <c>http://localhost:8000</c>;
/// with <c>BRIGHTER_AWS_IN_MEMORY=true</c> it is one <see cref="InMemoryAwsCloud"/> shared by the whole test run, so
/// no request leaves the process.
/// </summary>
internal static class DynamoDbTestEnvironment
{
    public static bool IsInMemory { get; } = IsSet(Environment.GetEnvironmentVariable("BRIGHTER_AWS_IN_MEMORY"));

    public static InMemoryAwsCloud Cloud { get; } = new();

    private static readonly HttpClientFactory s_sdkHttpClientFactory = new SyncCapableHttpClientFactory(Cloud);

    public static AWSCredentials Credentials { get; } = new BasicAWSCredentials("FakeAccessKey", "FakeSecretKey");

    /// <summary>
    /// A config for a client of DynamoDB Local or, in memory, of <see cref="Cloud"/>; for a test that builds its
    /// own client, such as a subclass of <see cref="AmazonDynamoDBClient"/>.
    /// </summary>
    public static AmazonDynamoDBConfig CreateConfig() =>
        IsInMemory
            ? new AmazonDynamoDBConfig
            {
                ServiceURL = AwsServiceEndpoints.GetServiceUrl(Cloud, AwsServiceType.DynamoDb).AbsoluteUri,
                AuthenticationRegion = Cloud.CurrentRegion,
                HttpClientFactory = s_sdkHttpClientFactory
            }
            : new AmazonDynamoDBConfig { ServiceURL = "http://localhost:8000" };

    public static AmazonDynamoDBClient CreateClient() => new(Credentials, CreateConfig());

    private static bool IsSet(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";

    /// <summary>
    /// Sends DynamoDB requests to the cloud, including the synchronous ones AWS SDK v3 makes (the DocumentModel's
    /// <c>DescribeTable</c>, even under <c>SaveAsync</c>), which <see cref="InMemoryAwsHttpMessageHandler"/>
    /// serves only through <c>SendAsync</c>.
    /// </summary>
    private sealed class SyncCapableHttpClientFactory(InMemoryAwsCloud cloud) : HttpClientFactory
    {
        private readonly HttpMessageHandler _handler =
            new SyncOverAsyncHandler(new InMemoryAwsHttpMessageHandler(cloud, AwsServiceType.DynamoDb));

        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(_handler, disposeHandler: false);

        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => false;
    }

    private sealed class SyncOverAsyncHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            SendAsync(request, cancellationToken).GetAwaiter().GetResult();
    }
}
