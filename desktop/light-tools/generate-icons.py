"""Regenerate the Windows icons from the approved LightTools SVGs."""

from io import BytesIO
from pathlib import Path
from struct import Struct

from PIL import Image
import skia


ROOT = Path(__file__).resolve().parent
SOURCES = ROOT.parents[1] / "assets" / "brand"
SIZES = (16, 20, 24, 32, 48, 64, 256)
MINT = b'fill="#31D69D"'
RECORDING_RED = b'fill="#FF5967"'
ICO_HEADER = Struct("<HHH")
ICO_ENTRY = Struct("<BBBBHHII")


def render(size, recording):
    source_size = size if size in (16, 32) else 256
    source_name = f"icon-a-{size}.svg" if size in (16, 32) else "icon-a.svg"
    svg = (SOURCES / source_name).read_bytes()
    if svg.count(MINT) != 1:
        raise ValueError(f"{source_name} must have one mint recording indicator")
    if recording:
        svg = svg.replace(MINT, RECORDING_RED)

    drawing = skia.SVGDOM.MakeFromStream(skia.MemoryStream(svg))
    if drawing is None:
        raise ValueError(f"Could not render {source_name}")
    surface = skia.Surface(size, size)
    canvas = surface.getCanvas()
    canvas.clear(skia.ColorTRANSPARENT)
    canvas.scale(size / source_size, size / source_size)
    drawing.render(canvas)
    png = surface.makeImageSnapshot().encodeToData()
    with Image.open(BytesIO(bytes(png))) as image:
        return image.convert("RGBA")


def write_icon(name, recording):
    directory = bytearray(ICO_HEADER.pack(0, 1, len(SIZES)))
    frames = bytearray()
    data_start = ICO_HEADER.size + len(SIZES) * ICO_ENTRY.size
    for size in SIZES:
        image = render(size, recording)
        with BytesIO() as buffer:
            if size == 256:
                image.save(buffer, "PNG")
                frame = buffer.getvalue()
            else:
                # .NET Framework Icon expects bitmap data for the small frames.
                image.save(buffer, "ICO", sizes=[(size, size)], bitmap_format="bmp")
                _, _, _, _, _, _, length, offset = ICO_ENTRY.unpack_from(
                    buffer.getbuffer(), ICO_HEADER.size
                )
                frame = buffer.getvalue()[offset : offset + length]
        dimension = size % 256
        directory.extend(ICO_ENTRY.pack(
            dimension, dimension, 0, 0, 1, 32, len(frame), data_start + len(frames)
        ))
        frames.extend(frame)
    (ROOT / name).write_bytes(directory + frames)


if __name__ == "__main__":
    write_icon("app.ico", recording=False)
    write_icon("recording.ico", recording=True)
