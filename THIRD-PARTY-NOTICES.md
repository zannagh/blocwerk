# Third-party notices

## Blocwerk hold detector, LibreYOLO

A second detector for the same job, in the files `blocwerk-holds-<date>-<size>.onnx` (for example `blocwerk-holds-2026-12-29-l.onnx` and `blocwerk-holds-2026-12-29-m.onnx`). None is part of this repository.

* **Training code:** [LibreYOLO](https://github.com/LibreYOLO/libreyolo) 1.10.0, MIT licence.
* **Start weights:** by the size in the file name, [LibreYOLO26s-obj365](https://huggingface.co/LibreYOLO/LibreYOLO26s-obj365), [LibreYOLO26m-obj365](https://huggingface.co/LibreYOLO/LibreYOLO26m-obj365) or [LibreYOLO26l-obj365](https://huggingface.co/LibreYOLO/LibreYOLO26l-obj365), all Apache-2.0 ([text](src/Blocwerk.Core/Recognition/Apache-2.0.txt)). LibreYOLO states that its backbone comes from D-FINE (Apache-2.0).
* **Training data:** the photos of [climbingcrux_model](https://github.com/mkurc1/climbingcrux_model) (below), for which no licence is stated, and Blocwerk's own photos.

## climbingcrux_model (hold detector)

Blocwerk finds climbing holds on wall photos with the model file `climbingcrux.onnx`. It is not part of this repository.

* **Source:** <https://github.com/mkurc1/climbingcrux_model> by Michał Kurcewicz. Its README links the trained model as a download.
* **Licence of that repository:** MIT, the text is below.
* **What the model file says about itself** (the metadata in `climbingcrux.onnx`): an Ultralytics YOLOv9c model, author `Ultralytics`, licence `AGPL-3.0 License (https://ultralytics.com/license)`.

```text
MIT License

Copyright (c) 2024 Michał Kurcewicz

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
