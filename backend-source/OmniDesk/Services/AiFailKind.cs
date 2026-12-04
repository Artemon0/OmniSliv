namespace OmniDesk.Services;

public enum AiFailKind
{
	RateLimit,
	Quota,
	Auth,
	Model,
	Transient,
	Fatal
}
