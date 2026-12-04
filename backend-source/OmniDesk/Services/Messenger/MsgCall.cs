namespace OmniDesk.Services.Messenger;

public sealed class MsgCall
{
	public string Dir { get; set; } = "out";

	public bool Video { get; set; }

	public long Dur { get; set; }

	public string Result { get; set; } = "ok";
}
