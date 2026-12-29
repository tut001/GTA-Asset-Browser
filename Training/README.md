# Private training workflow (maintainers only)

The Normal encoder is frozen. The experimental trainer learns small, category-specific contrast heads on its cached vectors. It is not full neural fine-tuning, and candidate heads are not automatically loaded by the application.

1. Run the exporter against the existing Normal-indexed GTA texture folder. Keep the private ZIP outside the repository. Do not publish the small texture previews or cached per-asset embeddings.
2. Review texture visuals and assign multiple labels (e.g. road, marked road, sidewalk, pavement, asphalt, sand, dirt, grass, transitions, wall, plaster, brick, concrete, rock, wood, roof, metal, glass, signs, clothing, decals and alpha masks). Record explicit reviewed negative labels too. Unreviewed does not mean negative.
3. Create a private CSV with columns `hash,tag,label,group,split`. Assign related texture variants, different resolutions, near duplicates, shared TXD families, and LODs to the same group, then designate groups train, validation or holdout. Never use holdout to select thresholds. Exact duplicate hashes are rejected across groups. Manually check near duplicates before splitting.
4. Run `python train.py private_dataset.zip labels.csv candidate.json` with NumPy (the application already has a portable NumPy runtime). The trainer requires at least five separate positive and negative families in each split, reports AP/precision/recall and rejects weak validation candidates. This is only an initial minimum, not a release quality guarantee.
5. Independently compare candidate search results to the full existing app baseline, including filename hybrid search, marked-road ordering, blended surfaces and dynamic facets. Integrate only categories that improve precision/recall on a fresh unseen set. Do not repeatedly tune on the same holdout.

Keep raw assets, previews, private labels and per-image embeddings out of GitHub. Publish methodology, aggregate benchmark results and approved derived coefficients only after reviewing rights and data provenance.
