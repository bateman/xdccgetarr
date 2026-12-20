// The parts of chart.js the Stats page uses, registered once (tree-shaken: no time
// scale, so no date adapter; the time axes are linear, in milliseconds).
import {
  BarElement,
  CategoryScale,
  Chart,
  Filler,
  LinearScale,
  LineElement,
  PointElement,
  Tooltip,
} from 'chart.js';

Chart.register(BarElement, CategoryScale, Filler, LinearScale, LineElement, PointElement, Tooltip);

export default Chart;
