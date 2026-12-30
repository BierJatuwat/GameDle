import { Pipe, type PipeTransform } from '@angular/core';

/** The pairs of an object, in the order the file wrote them. */
@Pipe({ name: 'keys' })
export class KeysPipe implements PipeTransform {
  transform(of: Record<string, string>): { key: string; value: string }[] {
    return Object.entries(of).map(([key, value]) => ({ key, value }));
  }
}
