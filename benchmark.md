# A model release with Blender open

A Windows test used an 8 GiB NVIDIA laptop GPU, an idle Qwen3.5 2B Q4_K_M instance in LM Studio with 4,096 tokens of context and maximum initial GPU offload, and the factory viewport in Blender 5.2.1 LTS.

The test kept the same viewport open on the same GPU during the two highlighted stages. KalaVRAM's automatic model controller detected a separate Blender process, unloaded the chosen instance and reloaded it after the viewport closed. Each reading below is the median of seven samples of free VRAM from `nvidia-smi` after settling.

| Stage | Free VRAM |
| --- | ---: |
| Initial baseline | 7,957 MiB |
| Model only | 5,587 MiB |
| **Model and Blender** | **5,418 MiB** |
| **Blender after unloading the model** | **7,788 MiB** |
| Model restored after closing Blender | 5,587 MiB |
| Final baseline after test cleanup | 7,957 MiB |

**Difference with Blender open** = 7,788 − 5,418 = **2,370 MiB (2.31 GiB)**.

The model returned with its previous identifier, key, quantization and context. The test took about 23 seconds to restore, including the eight-second cooldown. The UI screenshots use sample values. This single test measured available memory, with no timed render or frame-rate comparison.

To repeat the comparison, choose a dedicated idle model, leave automatic mode off, then open a fixed scene. Sample free memory before and after **Release now**, keeping the viewport and other GPU workloads unchanged. Use **Restore now** after closing the scene and check the instance in LM Studio.
