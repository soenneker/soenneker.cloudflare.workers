using System;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;

namespace Soenneker.Cloudflare.Workers.Tests;

public sealed class RequestPathTests
{
    [Test]
    public void Builders_preserve_the_configured_base_url_and_path_parameters()
    {
        using var adapter = new HttpClientRequestAdapter(new AnonymousAuthenticationProvider()) { BaseUrl = "https://example.invalid/custom" };

        Uri scripts = CloudflareWorkersUtil.BuildScripts(adapter, "acc").ToGetRequestInformation().URI;
        if (scripts.AbsoluteUri != "https://example.invalid/custom/accounts/acc/workers/scripts")
            throw new InvalidOperationException($"Unexpected request URI {scripts}");

        Uri script = CloudflareWorkersUtil.BuildScript(adapter, "acc", "project").ToGetRequestInformation().URI;
        if (script.AbsoluteUri != "https://example.invalid/custom/accounts/acc/workers/scripts/project")
            throw new InvalidOperationException($"Unexpected request URI {script}");

        Uri domains = CloudflareWorkersUtil.BuildDomains(adapter, "acc").ToGetRequestInformation().URI;
        if (domains.AbsoluteUri != "https://example.invalid/custom/accounts/acc/workers/domains")
            throw new InvalidOperationException($"Unexpected request URI {domains}");

        Uri domain = CloudflareWorkersUtil.BuildDomain(adapter, "acc", "domain").ToDeleteRequestInformation().URI;
        if (domain.AbsoluteUri != "https://example.invalid/custom/accounts/acc/workers/domains/domain")
            throw new InvalidOperationException($"Unexpected request URI {domain}");
    }
}
