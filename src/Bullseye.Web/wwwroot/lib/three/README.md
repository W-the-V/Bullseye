Three.js 0.187.0, reduced to the classes the bow builder uses. `entry.js` lists them. To build it again:

```
npm pack three@0.187.0        # then unpack it next to entry.js as node_modules/three
npx esbuild@0.28.2 entry.js --bundle --minify --format=esm --legal-comments=inline --outfile=three.min.js
```
