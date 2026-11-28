using System.Net;
using System.Text;
using System.Web;
using InMemoryAws;

namespace Paramore.Brighter.AWSScheduler.V4.Tests.TestDoubles;

/// <summary>
/// Answers IAM <c>GetRole</c>, which <see cref="InMemoryAwsCloud"/> does not emulate, as though the cloud's account
/// already has every role asked for, as the account the scheduler tests run against has the scheduler's role.
/// </summary>
internal sealed class FakeIdentityManagementService(InMemoryAwsCloud cloud) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var parameters = HttpUtility.ParseQueryString(body);
        if (parameters["Action"] != "GetRole")
        {
            throw new NotSupportedException($"The fake IAM does not serve '{parameters["Action"]}'.");
        }

        var roleName = parameters["RoleName"];
        var xml = $"""
                   <GetRoleResponse xmlns="https://iam.amazonaws.com/doc/2010-05-08/">
                     <GetRoleResult>
                       <Role>
                         <Path>/</Path>
                         <RoleName>{roleName}</RoleName>
                         <RoleId>AROAINMEMORYAWSROLE</RoleId>
                         <Arn>arn:aws:iam::{cloud.CurrentAccountId}:role/{roleName}</Arn>
                         <CreateDate>2026-01-01T00:00:00Z</CreateDate>
                       </Role>
                     </GetRoleResult>
                     <ResponseMetadata><RequestId>{Guid.NewGuid()}</RequestId></ResponseMetadata>
                   </GetRoleResponse>
                   """;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "text/xml") };
    }
}
