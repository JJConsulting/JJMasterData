using System;
using JJMasterData.Core.DataManager.Importation.Background;

namespace JJMasterData.Core.Events.Args;

public class FormAfterImportEventArgs : EventArgs
{
    public required ImportJobResult JobResult { get; init; }
}