using System;
using Amazon;
using Amazon.Runtime;
using Paramore.Brighter.MessagingGateway.AWSSQS.V4;
using Paramore.Brighter.Transformers.AWS.V4;

namespace Paramore.Brighter.AWS.V4.Tests.Helpers;

public static class GatewayFactory
{
    public static AWSMessagingGatewayConnection CreateFactory()
    {
        var (credentials, region) = AwsTestEnvironment.GetAwsCredentials();
        return CreateFactory(credentials, region, config =>
        {

        });
    }

    public static AWSMessagingGatewayConnection CreateFactory(Action<ClientConfig> clientConfig)
    {
        var (credentials, region) = AwsTestEnvironment.GetAwsCredentials();
        return CreateFactory(credentials, region, clientConfig);
    }

    public static AWSMessagingGatewayConnection CreateFactory(
        AWSCredentials credentials,
        RegionEndpoint region,
        Action<ClientConfig>? config = null)
    {
        return new AWSMessagingGatewayConnection(credentials, region,
            cfg =>
            {
                config?.Invoke(cfg);
                UseTestEndpoint(cfg);
            });
    }

    public static AWSS3Connection CreateS3Connection()
    {
        var (credentials, region) = AwsTestEnvironment.GetAwsCredentials();
        return new AWSS3Connection(credentials, region, UseTestEndpoint);
    }

    private static void UseTestEndpoint(ClientConfig cfg)
    {
        if (AwsTestEnvironment.UseInMemoryCloud(cfg))
        {
            return;
        }

        var serviceUrl = Environment.GetEnvironmentVariable("AWS_SERVICE_URL");
        if (!string.IsNullOrWhiteSpace(serviceUrl))
        {
            cfg.ServiceURL = serviceUrl;
        }
    }
}
