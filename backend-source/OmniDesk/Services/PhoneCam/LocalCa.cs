using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using OmniDesk.Core;

namespace OmniDesk.Services.PhoneCam;

public sealed class LocalCa(string dir)
{
	private readonly string _file = Path.Combine(dir, "ca.bin");

	private X509Certificate2? _ca;

	public X509Certificate2 Root => _ca ?? (_ca = LoadOrCreate());

	public string Fingerprint => string.Join(":", from c in Convert.ToHexString(SHA256.HashData(Root.RawData)).Substring(0, 16).Chunk(4)
		select new string(c));

	public byte[] RootDer => Root.Export(X509ContentType.Cert);

	private X509Certificate2 LoadOrCreate()
	{
		try
		{
			if (File.Exists(_file))
			{
				byte[] pfx = UserProtect.Unprotect(File.ReadAllBytes(_file));
				X509Certificate2 c = X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
				if (c.HasPrivateKey && c.NotAfter > DateTime.Now.AddDays(30.0))
				{
					return c;
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Вебка с телефона: корневой сертификат повреждён — создаю новый", ex);
		}
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest req = new CertificateRequest("CN=OmniDesk Local CA (" + Environment.MachineName + "), O=OmniDesk", key, HashAlgorithmName.SHA256);
		req.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: true, 0, critical: true));
		req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.KeyCertSign, critical: true));
		req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, critical: false));
		using X509Certificate2 cert = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1.0), DateTimeOffset.Now.AddYears(10));
		byte[] bytes = cert.Export(X509ContentType.Pfx);
		Directory.CreateDirectory(dir);
		File.WriteAllBytes(_file, UserProtect.Protect(bytes));
		Log.Info("Вебка с телефона: создан корневой сертификат");
		return X509CertificateLoader.LoadPkcs12(bytes, null, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
	}

	public X509Certificate2 Server(IEnumerable<string> ips)
	{
		X509Certificate2 ca = Root;
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest req = new CertificateRequest("CN=OmniDesk (" + Environment.MachineName + ")", key, HashAlgorithmName.SHA256);
		SubjectAlternativeNameBuilder san = new SubjectAlternativeNameBuilder();
		san.AddDnsName("localhost");
		try
		{
			san.AddDnsName(Environment.MachineName.ToLowerInvariant());
		}
		catch
		{
		}
		san.AddIpAddress(IPAddress.Loopback);
		foreach (string ip in ips.Distinct())
		{
			if (IPAddress.TryParse(ip, out IPAddress a))
			{
				san.AddIpAddress(a);
			}
		}
		req.CertificateExtensions.Add(san.Build());
		req.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
		req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
		req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection
		{
			new Oid("1.3.6.1.5.5.7.3.1")
		}, critical: false));
		req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, critical: false));
		req.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, includeKeyIdentifier: true, includeIssuerAndSerial: false));
		using X509Certificate2 issued = req.Create(ca, DateTimeOffset.Now.AddDays(-1.0), DateTimeOffset.Now.AddDays(397.0), RandomNumberGenerator.GetBytes(16));
		using X509Certificate2 withKey = issued.CopyWithPrivateKey(key);
		return X509CertificateLoader.LoadPkcs12(withKey.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
	}
}
