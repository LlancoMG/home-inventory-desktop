using HomeInventory.Application.Common;

namespace HomeInventory.Application.Attachments;

public static class AttachmentErrors
{
    public static readonly Error NotFound = new("Attachment.NotFound", "No se encontró el archivo adjunto.", ErrorType.NotFound);
    public static readonly Error OwnerNotFound = new("Attachment.OwnerNotFound", "No se encontró la entidad a la que se asocia la foto.", ErrorType.NotFound);
    public static readonly Error InvalidContentType = new("Attachment.InvalidContentType", "El formato de imagen no está permitido o no es compatible.", ErrorType.Validation);
    public static readonly Error EmptyContent = new("Attachment.EmptyContent", "El archivo de imagen no puede estar vacío.", ErrorType.Validation);
    public static readonly Error FileTooLarge = new("Attachment.FileTooLarge", "El archivo supera el tamaño máximo permitido (20 MB).", ErrorType.Validation);
    public static readonly Error ContentReadFailed = new("Attachment.ContentReadFailed", "No se pudo recuperar el archivo cifrado o se encuentra corrupto.", ErrorType.Validation);
}
