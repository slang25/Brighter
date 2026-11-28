using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using InMemoryAws;

namespace Paramore.Brighter.AWS.V4.Tests.TestDoubles;

/// <summary>
/// Answers STS <c>GetCallerIdentity</c>, which <see cref="InMemoryAwsCloud"/> does not emulate, with the cloud's
/// account, so that the ARNs Brighter builds from it name the cloud's resources.
/// </summary>
internal sealed class FakeSecurityTokenService(InMemoryAwsCloud cloud) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var action = HttpUtility.ParseQueryString(body)["Action"];
        if (action != "GetCallerIdentity")
        {
            throw new NotSupportedException($"The fake STS does not serve '{action}'.");
        }

        var xml = $"""
                   <GetCallerIdentityResponse xmlns="https://sts.amazonaws.com/doc/2011-06-15/">
                     <GetCallerIdentityResult>
                       <Arn>arn:aws:iam::{cloud.CurrentAccountId}:user/brighter-tests</Arn>
                       <UserId>{cloud.CurrentUserId}</UserId>
                       <Account>{cloud.CurrentAccountId}</Account>
                     </GetCallerIdentityResult>
                     <ResponseMetadata><RequestId>{Guid.NewGuid()}</RequestId></ResponseMetadata>
                   </GetCallerIdentityResponse>
                   """;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "text/xml") };
    }
}
