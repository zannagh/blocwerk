# Third-party notices

## Blocwerk hold detector, LibreYOLO

A second detector for the same job, in the file `blocwerk-holds-<date>-l.onnx` (for example `blocwerk-holds-2026-12-29-l.onnx`). It is not part of this repository.

* **Training code:** [LibreYOLO](https://github.com/LibreYOLO/libreyolo) 1.10.0, MIT licence.
* **Start weights:** [LibreYOLO26l-obj365](https://huggingface.co/LibreYOLO/LibreYOLO26l-obj365), Apache-2.0 ([text](src/Blocwerk.Core/Recognition/Apache-2.0.txt)). Their NOTICE file follows below. A model of another size needs the NOTICE of its own start weights here before it is handed out.
* **Training data:** the photos and labels of [climbingcrux_model](https://github.com/mkurc1/climbingcrux_model) (below), where no licence of its own is stated for the data, and Blocwerk's own photos. Part of the training labels are holds that the earlier detector (climbingcrux.onnx) had found on our own walls and that people kept or corrected.

The NOTICE file of LibreYOLO26l-obj365:

```text
LibreYOLO26l-obj365
Copyright (c) 2026 Xuban Ceccon

These weights are trained by the LibreYOLO project. They build on the work below.

D-FINE
  https://github.com/Peterande/D-FINE
  Copyright (c) 2024 The D-FINE Authors. Apache License, Version 2.0.
  Used: the HGNetv2 backbone weights of dfine_l_obj365.pth, as initialization.
  Changes: backbone adapted to LibreYOLO26 and trained further.

PaddleClas
  https://github.com/PaddlePaddle/PaddleClas
  Copyright (c) PaddlePaddle Authors. Apache License, Version 2.0.
  The original authors of HGNetv2 and its ImageNet weights, which D-FINE started from.

timm
  https://github.com/huggingface/pytorch-image-models
  Copyright Ross Wightman. Apache License, Version 2.0.
  The PyTorch version of HGNetv2 that our code loads.

OpenMMLab MMDetection
  https://github.com/open-mmlab/mmdetection
  Copyright (c) OpenMMLab. Apache License, Version 2.0.
  The list of Objects365 class names comes from here.

Objects365 v2
  https://www.objects365.org
  Annotations: Objects365 Consortium, CC BY 4.0. Images: their respective Flickr authors.
```

## Blocwerk pull direction model

It suggests which way a climber pulls a hold, in the file `pull-direction-<date>.onnx` (for example `pull-direction-2026-12-30.onnx`). It is not part of this repository.

* **Start weights:** [timm/resnet18.a1_in1k](https://huggingface.co/timm/resnet18.a1_in1k), revision `491b427b45c94c7fb0e78b5474cc919aff584bbf`, Copyright 2019 Ross Wightman, Apache-2.0 by their model card ([text](src/Blocwerk.Core/Recognition/Apache-2.0.txt)).
* **Changes to them:** a fourth input channel for the hold's outline, a new output layer, and further training.
* **What they were trained on:** ImageNet-1k, whose photos are meant for non-commercial research. Their publisher gives the weights out under Apache-2.0 all the same; we state it here because no licence settles it.
* **Training photo and directions:** Blocwerk's own.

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
