import { render } from '@testing-library/react';
import React from 'react';
import breakableName from 'Utilities/String/breakableName';

describe('breakableName', () => {
  it('lets a release name wrap after . _ - and keeps its text', () => {
    const { container } = render(<span>{breakableName('Some.Show_S01E01-GRP.mkv')}</span>);
    const span = container.firstChild as HTMLElement;
    expect(span.textContent).toBe('Some.Show_S01E01-GRP.mkv');
    expect(span.querySelectorAll('wbr')).toHaveLength(4);
    expect(span.innerHTML).toBe('Some.<wbr>Show_<wbr>S01E01-<wbr>GRP.<wbr>mkv');
  });
});
