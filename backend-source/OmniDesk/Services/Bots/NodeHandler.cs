using System.Threading.Tasks;

namespace OmniDesk.Services.Bots;

public delegate Task<string?> NodeHandler(NodeCtx c);
