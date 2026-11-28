using Amazon;
using Amazon.Runtime;
using Paramore.Brighter.MessagingGateway.AWSSQS.V4;

namespace Paramore.Brighter.AWSScheduler.V4.Tests.Helpers;

public class GatewayFactory
{
    public static AWSMessagingGatewayConnection CreateFactory()
    {
        var (credentials, region) = AwsTestEnvironment.GetAwsCredentials();
        return CreateFactory(credentials, region, config => { });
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
                AwsTestEnvironment.UseInMemoryCloud(cfg);
            });
    }
}
