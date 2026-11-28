using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Amazon;
using Amazon.Runtime;
using InMemoryAws;
using InMemoryAws.Http;
using Microsoft.Extensions.DependencyInjection;
using Paramore.Brighter.AWS.V4.Tests.TestDoubles;
using Paramore.Brighter.Transformers.AWS.V4;

namespace Paramore.Brighter.AWS.V4.Tests.Helpers;

/// <summary>
/// Where the AWS tests send their requests. By default that is a real AWS account, or the emulator at
/// <c>AWS_SERVICE_URL</c>; with <c>BRIGHTER_AWS_IN_MEMORY=true</c> it is one <see cref="InMemoryAwsCloud"/>
/// shared by the whole test run, so no request leaves the process.
/// </summary>
/// <remarks>
/// The cloud serves SQS, SNS and S3. STS, which it does not emulate, is answered by
/// <see cref="FakeSecurityTokenService"/> so that the account id Brighter reads from it matches the cloud's.
/// </remarks>
internal static class AwsTestEnvironment
{
    private static readonly RegionEndpoint s_inMemoryRegion = RegionEndpoint.EUWest1;

    public static bool IsInMemory { get; } = IsSet(Environment.GetEnvironmentVariable("BRIGHTER_AWS_IN_MEMORY"));

    public static InMemoryAwsCloud Cloud { get; } = new() { CurrentRegion = s_inMemoryRegion.SystemName };

    private static readonly HttpMessageHandler s_securityTokenService = new FakeSecurityTokenService(Cloud);

    private static readonly HttpClientFactory s_sdkHttpClientFactory = Cloud.CreateAwsSdkHttpClientFactory(
        config => new HttpClient(HandlerForUnemulatedService(config.RegionEndpointServiceName), disposeHandler: false));

    private static readonly HttpMessageHandler s_hostRoutingHandler = new HostRoutingHandler();

    public static (AWSCredentials Credentials, RegionEndpoint Region) GetAwsCredentials() =>
        IsInMemory
            ? (new BasicAWSCredentials("brighter-tests", "in-memory"), s_inMemoryRegion)
            : CredentialsChain.GetAwsCredentials();

    public static string GetBucketAddressTemplate() =>
        IsInMemory ? S3LuggageOptions.DefaultBucketAddressTemplate : CredentialsChain.GetBucketAddressTemplate();

    /// <summary>
    /// Points an AWS SDK client config at the in-memory cloud, unless the test gave it its own HTTP client
    /// factory, which must then send to <see cref="CreateHttpMessageHandler"/> itself.
    /// </summary>
    /// <returns><see langword="true"/> when the config now talks to the in-memory cloud.</returns>
    public static bool UseInMemoryCloud(ClientConfig config)
    {
        if (!IsInMemory)
        {
            return false;
        }

        config.HttpClientFactory ??= s_sdkHttpClientFactory;
        return true;
    }

    /// <summary>
    /// The innermost handler for an <see cref="HttpClient"/> that sends AWS requests: the network, or, in memory,
    /// a handler that routes each request to the cloud by the service its host names.
    /// </summary>
    public static HttpMessageHandler CreateHttpMessageHandler() =>
        IsInMemory ? new NonDisposingHandler(s_hostRoutingHandler) : new HttpClientHandler();

    /// <summary>
    /// Registers .NET's <see cref="IHttpClientFactory"/>, whose clients send to the in-memory cloud when the tests
    /// run in memory.
    /// </summary>
    public static IServiceCollection AddAwsTestHttpClient(this IServiceCollection services)
    {
        services.AddHttpClient();
        if (IsInMemory)
        {
            services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(CreateHttpMessageHandler));
        }

        return services;
    }

    private static HttpMessageHandler HandlerForUnemulatedService(string serviceName) => serviceName switch
    {
        "sts" => s_securityTokenService,
        _ => throw new NotSupportedException($"The in-memory AWS tests do not serve '{serviceName}'.")
    };

    private static bool IsSet(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";

    private sealed class HostRoutingHandler : HttpMessageHandler
    {
        private static readonly string[] s_emulatedServices = ["sqs", "sns", "s3"];

        private readonly HttpMessageInvoker[] _emulated = s_emulatedServices
            .Select(name =>
            {
                AwsServiceEndpoints.TryGetServiceType(name, out var serviceType);
                return new HttpMessageInvoker(new InMemoryAwsHttpMessageHandler(Cloud, serviceType));
            })
            .ToArray();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var serviceName = ServiceNameOf(request.RequestUri!);
            var emulated = Array.IndexOf(s_emulatedServices, serviceName);
            var invoker = emulated >= 0
                ? _emulated[emulated]
                : new HttpMessageInvoker(HandlerForUnemulatedService(serviceName), disposeHandler: false);
            return invoker.SendAsync(request, cancellationToken);
        }

        /// <summary>
        /// The service an AWS endpoint host names, such as <c>sqs</c> in <c>sqs.eu-west-1.amazonaws.com</c> or
        /// <c>s3</c> in the virtual-hosted <c>bucket.s3.eu-west-1.amazonaws.com</c>.
        /// </summary>
        private static string ServiceNameOf(Uri uri)
        {
            var labels = uri.Host.Split('.');
            return labels.FirstOrDefault(label => label is "sqs" or "sns" or "s3" or "sts")
                   ?? throw new NotSupportedException($"The in-memory AWS tests cannot tell which service '{uri.Host}' is.");
        }
    }

    private sealed class NonDisposingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override void Dispose(bool disposing)
        {
        }
    }
}
