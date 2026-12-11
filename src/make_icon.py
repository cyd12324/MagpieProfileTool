"""Build the supplied image into a multi-resolution Windows icon (Pillow required)."""
from pathlib import Path
from PIL import Image
root = Path(__file__).resolve().parent
source = Image.open(root / 'App-source.png').convert('RGBA')
side = max(source.size)
square = Image.new('RGBA', (side, side), (0, 0, 0, 0))
square.alpha_composite(source, ((side-source.width)//2, (side-source.height)//2))
icon = square.resize((256, 256), Image.Resampling.LANCZOS)
icon.save(root / 'App.ico', sizes=[(n,n) for n in (16,20,24,32,40,48,64,128,256)])
icon.save(root / 'App-preview.png')
print('Created nine-resolution App.ico')
