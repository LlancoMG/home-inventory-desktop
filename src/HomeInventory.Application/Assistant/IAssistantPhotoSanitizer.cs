using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Prepara una foto en memoria antes de enviarla al modelo de visión: valida
/// tamaño y formato, reencuadra hasta un máximo de 1600 px y recodifica a JPEG
/// sin metadatos EXIF ni ubicación GPS.
/// </summary>
public interface IAssistantPhotoSanitizer
{
    Result<AssistantPhotoContent> Sanitize(AssistantPhotoContent raw_photo);

    /// <summary>
    /// Recorta una foto ya saneada al recuadro del artículo, con un pequeño
    /// margen, y la devuelve como JPEG sin metadatos.
    /// </summary>
    Result<AssistantPhotoContent> Crop(AssistantPhotoContent sanitized_photo, AssistantBoundingBox box);
}
