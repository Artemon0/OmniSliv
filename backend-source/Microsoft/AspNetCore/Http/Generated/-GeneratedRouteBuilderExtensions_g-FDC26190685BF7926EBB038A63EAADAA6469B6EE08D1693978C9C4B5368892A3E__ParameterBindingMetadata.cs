using System.CodeDom.Compiler;
using System.Reflection;
using Microsoft.AspNetCore.Http.Metadata;

namespace Microsoft.AspNetCore.Http.Generated;

[GeneratedCode("Microsoft.AspNetCore.Http.RequestDelegateGenerator, Version=10.0.2.0, Culture=neutral, PublicKeyToken=adb9793829ddae60", "10.0.2.0")]
internal sealed class _003CGeneratedRouteBuilderExtensions_g_003EFDC26190685BF7926EBB038A63EAADAA6469B6EE08D1693978C9C4B5368892A3E__ParameterBindingMetadata : IParameterBindingMetadata
{
	public string Name { get; }

	public bool HasTryParse { get; }

	public bool HasBindAsync { get; }

	public ParameterInfo ParameterInfo { get; }

	public bool IsOptional { get; }

	internal _003CGeneratedRouteBuilderExtensions_g_003EFDC26190685BF7926EBB038A63EAADAA6469B6EE08D1693978C9C4B5368892A3E__ParameterBindingMetadata(string name, ParameterInfo parameterInfo, bool hasTryParse = false, bool hasBindAsync = false, bool isOptional = false)
	{
		Name = name;
		ParameterInfo = parameterInfo;
		HasTryParse = hasTryParse;
		HasBindAsync = hasBindAsync;
		IsOptional = isOptional;
	}
}
