"""Assemble the primitive declarations and shared lexer for the data pipeline."""
from pathlib import Path
import re
import sys

HERE = Path(__file__).resolve().parent
FOUNDATION = HERE.parents[1] / 'stdlib/foundation'


def prepare(out):
    out.mkdir(parents=True, exist_ok=True)
    primitives = (FOUNDATION/'primitives.plato').read_text(encoding='utf8')
    types = re.findall(r'^(?:unique )?primitive [A-Za-z0-9]+(?:<[^>]+>)?', primitives, re.M)
    intrinsic = (FOUNDATION/'intrinsics.library.plato').read_text(encoding='utf8')
    signatures = re.findall(r'^    [A-Za-z].*?;', intrinsic, re.M)
    content = '\n'.join(t+' { }' for t in types)
    content += '\nlibrary Intrinsics\n{\n'+'\n'.join(signatures)+'\n}\n'
    (out/'primitives.plato').write_text(content, encoding='utf8')
    lexer = (HERE.parent/'step-batch/step.plato').read_text(encoding='utf8')
    (out/'lexer.plato').write_text(lexer.replace('    ToInteger(c: Character): Integer;', ''), encoding='utf8')
    for path in HERE.glob('*.plato'):
        (out/path.name).write_bytes(path.read_bytes())


if __name__ == '__main__':
    prepare(Path(sys.argv[1]))
