using QRCoder;

namespace IAConector.Desktop.Services;

public interface IQrCodeRenderer {
    byte[] Png(string text);
}

internal sealed class QrCodeRenderer : IQrCodeRenderer {

    private const int _pixelsPerModule = 8;

    public byte[] Png(string text) {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(_pixelsPerModule);
    }
}
