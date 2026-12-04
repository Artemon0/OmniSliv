using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;

namespace Microsoft.AspNetCore.Http.Generated;

internal sealed class _003CGeneratedRouteBuilderExtensions_g_003EFDC26190685BF7926EBB038A63EAADAA6469B6EE08D1693978C9C4B5368892A3E__DisableCookieRedirectMetadata : IDisableCookieRedirectMetadata
{
	public static readonly _003CGeneratedRouteBuilderExtensions_g_003EFDC26190685BF7926EBB038A63EAADAA6469B6EE08D1693978C9C4B5368892A3E__DisableCookieRedirectMetadata Instance = new _003CGeneratedRouteBuilderExtensions_g_003EFDC26190685BF7926EBB038A63EAADAA6469B6EE08D1693978C9C4B5368892A3E__DisableCookieRedirectMetadata();

	private _003CGeneratedRouteBuilderExtensions_g_003EFDC26190685BF7926EBB038A63EAADAA6469B6EE08D1693978C9C4B5368892A3E__DisableCookieRedirectMetadata()
	{
	}

	public static void AddMetadataIfMissing(EndpointBuilder builder)
	{
		if (!builder.Metadata.Any((object m) => m is IDisableCookieRedirectMetadata))
		{
			builder.Metadata.Add(Instance);
		}
	}
}
